use super::*;
use sha2::{Digest, Sha256};
const ROOT: &str = "https://github.com/scoroberton/LightReplay/releases";
pub const VERSION: &str = env!("CARGO_PKG_VERSION");
#[derive(serde::Deserialize, Clone)]
pub struct Release {
    version: String,
    bytes: u64,
    sha256: String,
}
fn version(s: &str) -> Result<[u32; 3]> {
    let v = s
        .split('.')
        .map(str::parse::<u32>)
        .collect::<std::result::Result<Vec<_>, _>>()
        .map_err(|_| err("Неверная версия"))?;
    let [a, b, c]: [u32; 3] = v.try_into().map_err(|_| err("Неверная версия"))?;
    if format!("{a}.{b}.{c}") != s {
        return Err(err("Неверная версия"));
    }
    Ok([a, b, c])
}
fn fetch(url: &str, max: u64) -> Result<Vec<u8>> {
    let curl = PathBuf::from(std::env::var_os("SystemRoot").ok_or_else(|| err("Windows"))?)
        .join("System32/curl.exe");
    let out = Command::new(curl)
        .creation_flags(0x08000000)
        .args([
            "-q",
            "-fsSL",
            "--proto",
            "=https",
            "--proto-redir",
            "=https",
            "--max-filesize",
            &max.to_string(),
            "--max-time",
            "120",
            url,
        ])
        .output()?;
    if !out.status.success() || out.stdout.len() as u64 > max {
        return Err(err("Не удалось загрузить обновление с GitHub"));
    }
    Ok(out.stdout)
}
fn latest() -> Result<Option<Release>> {
    let r: Release = serde_json::from_slice(&fetch(
        &format!("{ROOT}/latest/download/update.json"),
        8192,
    )?)?;
    if version(&r.version)? <= version(VERSION)? {
        return Ok(None);
    }
    if !(1..=300_000_000).contains(&r.bytes) || r.sha256.len() != 64 {
        return Err(err("Некорректное описание обновления"));
    }
    Ok(Some(r))
}
impl Release {
    fn valid(&self, data: &[u8]) -> bool {
        data.len() as u64 == self.bytes
            && self
                .sha256
                .eq_ignore_ascii_case(&format!("{:x}", Sha256::digest(data)))
    }
    fn download(&self) -> Result<PathBuf> {
        let data = fetch(
            &format!("{ROOT}/download/v{}/LightReplay-Setup.exe", self.version),
            self.bytes,
        )?;
        if !self.valid(&data) {
            return Err(err("Контрольная сумма установщика не совпадает"));
        }
        let folder = std::env::temp_dir().join(format!(
            "LightReplay-{}-{}",
            std::process::id(),
            capture::stamp()
        ));
        fs::create_dir(&folder)?;
        let file = folder.join("LightReplay-Setup.exe");
        let mut f = File::create_new(&file)?;
        f.write_all(&data)?;
        f.sync_all()?;
        Ok(file)
    }
}
pub struct Updates {
    tx: mpsc::Sender<()>,
    available: Arc<Mutex<Option<Release>>>,
    message: mpsc::Receiver<String>,
    downloading: Arc<AtomicBool>,
}
impl Updates {
    pub fn new(ctx: &egui::Context) -> Self {
        let (tx, rx) = mpsc::channel();
        let (send, message) = mpsc::channel();
        let available = Arc::new(Mutex::new(None::<Release>));
        let state = available.clone();
        let ctx = ctx.clone();
        if !std::env::args().any(|a| a == "--ui-check") {
            thread::spawn(move || {
                let mut manual = false;
                loop {
                    match latest() {
                        Ok(v) => {
                            let mut slot = state.lock().unwrap();
                            if let Some(ref r) = v {
                                if manual
                                    || slot.as_ref().is_none_or(|old| old.version != r.version)
                                {
                                    os::notice(
                                        &format!(
                                            "Доступна версия {}. Нажмите «Обновить» в LightReplay.",
                                            r.version
                                        ),
                                        false,
                                    );
                                }
                            } else if manual {
                                let _ =
                                    send.send(format!("Установлена актуальная версия {VERSION}"));
                            }
                            *slot = v;
                        }
                        Err(e) => {
                            if manual {
                                let _ = send.send(e.to_string());
                            }
                        }
                    }
                    ctx.request_repaint();
                    manual = match rx.recv_timeout(Duration::from_secs(6 * 3600)) {
                        Ok(()) => true,
                        Err(mpsc::RecvTimeoutError::Timeout) => false,
                        Err(_) => break,
                    };
                }
            });
        }
        Self {
            tx,
            available,
            message,
            downloading: Arc::default(),
        }
    }
    pub fn button(
        &self,
        ui: &mut egui::Ui,
        locked: bool,
        actions: &mpsc::Sender<capture::Action>,
        info: &mut String,
    ) {
        if let Ok(msg) = self.message.try_recv() {
            *info = msg
        }
        let current = self.available.lock().unwrap().clone();
        if self.downloading.load(Ordering::Acquire) {
            ui.spinner();
            ui.label("Загрузка…");
            return;
        }
        let title = current
            .as_ref()
            .map(|r| format!("Обновить до {}", r.version))
            .unwrap_or_else(|| "Обновления".to_string());
        if !ui.button(title).clicked() {
            return;
        }
        info.clear();
        let Some(r) = current else {
            let _ = self.tx.send(());
            return;
        };
        if locked {
            *info = "Сначала остановите буфер и запись".into();
            return;
        }
        if rfd::MessageDialog::new()
            .set_title("LightReplay")
            .set_description(format!(
                "Скачать версию {} с GitHub и открыть установщик? Приложение закроется.",
                r.version
            ))
            .set_buttons(rfd::MessageButtons::YesNo)
            .show()
            != rfd::MessageDialogResult::Yes
        {
            return;
        }
        self.downloading.store(true, Ordering::Release);
        let busy = self.downloading.clone();
        let tx = actions.clone();
        let ctx = ui.ctx().clone();
        thread::spawn(move || {
            let _ = tx.send(capture::Action::Upgrade(r.download()));
            busy.store(false, Ordering::Release);
            ctx.request_repaint();
        });
    }
}
#[test]
fn integrity() {
    assert!(version("1.2.0").unwrap() > version("1.1.3").unwrap());
    assert!(version("1.2.0/..").is_err());
    let r = Release {
        version: "1.2.1".into(),
        bytes: 3,
        sha256: format!("{:x}", Sha256::digest(b"abc")),
    };
    assert!(r.valid(b"abc"));
    assert!(!r.valid(b"abd"));
}
