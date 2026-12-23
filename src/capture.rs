use super::*;
#[derive(Clone, Debug, PartialEq)]
pub struct Screen {
    pub name: String,
    pub w: i32,
    pub h: i32,
    x: i32,
    y: i32,
    index: Option<u32>,
}
pub fn screens() -> Vec<Screen> {
    use windows::Win32::Graphics::Dxgi::*;
    let mut v = vec![];
    unsafe {
        if let Ok(factory) = CreateDXGIFactory1::<IDXGIFactory1>() {
            for a in 0..16 {
                let Ok(adapter) = factory.EnumAdapters1(a) else {
                    break;
                };
                for i in 0..32 {
                    let Ok(out) = adapter.EnumOutputs(i) else {
                        break;
                    };
                    let Ok(d) = out.GetDesc() else { continue };
                    if !d.AttachedToDesktop.as_bool() {
                        continue;
                    }
                    let r = d.DesktopCoordinates;
                    let name = String::from_utf16_lossy(&d.DeviceName)
                        .trim_end_matches('\0')
                        .to_owned();
                    v.push(Screen {
                        name,
                        w: r.right - r.left,
                        h: r.bottom - r.top,
                        x: r.left,
                        y: r.top,
                        index: if a == 0 { Some(i) } else { None },
                    });
                }
            }
        }
    }
    v.sort_by_key(|s| s.x != 0 || s.y != 0);
    v
}
pub fn target(c: &Config) -> Result<Screen> {
    screens()
        .into_iter()
        .find(|s| c.monitor.is_empty() || s.name == c.monitor)
        .ok_or_else(|| err("Проверьте выбранный монитор"))
}
pub fn cameras() -> Vec<String> {
    let Ok(o) = Command::new(exe())
        .args("-hide_banner -list_devices true -f dshow -i dummy".split_whitespace())
        .creation_flags(0x08000000)
        .output()
    else {
        return vec![];
    };
    String::from_utf8_lossy(&o.stderr)
        .lines()
        .filter(|l| l.contains("(video)"))
        .filter_map(|l| l.split('"').nth(1).map(str::to_string))
        .collect()
}
fn nvenc() -> bool {
    static NV: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    *NV.get_or_init(|| {
        ff(&exe(), Path::new("."))
            .args(
                "-f lavfi -i color=s=640x480 -frames:v 1 -c:v h264_nvenc -preset p2 -f null -"
                    .split_whitespace(),
            )
            .output()
            .is_ok_and(|o| o.status.success())
    })
}
fn graph(c: &Config, s: &Screen, software: bool, fallback: bool, test: bool) -> (String, String) {
    let mut args = vec![];
    let mut src = if test {
        format!("testsrc2=size=1280x720:rate={}", c.fps)
    } else if let Some(idx) = s.index.filter(|_| !fallback) {
        let mut d = format!("ddagrab=output_idx={idx}:framerate={}", c.fps);
        if software || c.hd || !c.cameras.is_empty() {
            d.push_str(",hwdownload,format=bgra")
        }
        d
    } else {
        args.push(format!("-f\ngdigrab\n-framerate\n{}\n-offset_x\n{}\n-offset_y\n{}\n-video_size\n{}x{}\n-i\ndesktop",c.fps,s.x,s.y,s.w,s.h));
        "[1:v]null".to_owned()
    };
    src.push_str(",setpts=PTS-STARTPTS");
    if c.hd {
        src.push_str(",scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=fast_bilinear,format=yuv420p,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1")
    } else if software || test || !args.is_empty() || !c.cameras.is_empty() {
        src.push_str(",crop=trunc(iw/2)*2:trunc(ih/2)*2,format=yuv420p")
    }
    let (w, h) = if c.hd {
        (1920, 1080)
    } else if test {
        (1280, 720)
    } else {
        (s.w, s.h)
    };
    for (i, name) in c.cameras.iter().enumerate() {
        let [x, y, a, b, l, r, t, d, f] = c.layout(i);
        let cam = if test {
            "testsrc=size=320x240:rate=25,".into()
        } else {
            args.push(format!("-f\ndshow\n-rtbufsize\n64M\n-i\nvideo={name}"));
            format!("[{}:v]", args.len())
        };
        let (cw, ch) = (w * a / 1000 & !1, h * b / 1000 & !1);
        let flip = if f == 1 { "hflip," } else { "" };
        src+=&format!("[base{i}];{cam}setpts=PTS-STARTPTS,crop=iw*{}/100:ih*{}/100:iw*{l}/100:ih*{t}/100,{flip}scale={cw}:{ch}:force_original_aspect_ratio=increase:force_divisible_by=2,crop={cw}:{ch},setsar=1,format=yuv420p[cam{i}];[base{i}][cam{i}]overlay=x={}:y={}:eof_action=pass",100-l-r,100-t-d,w*x/1000&!1,h*y/1000&!1);
    }
    (args.join("\n"), src)
}
pub fn stamp() -> String {
    format!(
        "{}",
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_millis()
    )
}
struct Capture {
    session: Option<Session>,
    streams: Vec<cpal::Stream>,
    dir: PathBuf,
    screen: Screen,
    began: Instant,
    output: Option<PathBuf>,
    last: String,
    changed: Instant,
}
impl Capture {
    fn start(c: &Config, out: Option<PathBuf>, attempt: usize, test: bool) -> Result<Self> {
        let s = if test {
            Screen {
                name: "test".into(),
                w: 1280,
                h: 720,
                x: 0,
                y: 0,
                index: None,
            }
        } else {
            target(c)?
        };
        let cpu = attempt >= 2 || !nvenc();
        let (args, filter) = graph(c, &s, cpu, attempt >= 4, test);
        fs::create_dir_all(storage())?;
        let dir = storage().join(format!(
            ".buffer-{}-{}-{}",
            std::process::id(),
            stamp(),
            out.is_some()
        ));
        fs::create_dir(&dir)?;
        let mut cap = Self {
            session: None,
            streams: vec![],
            dir,
            screen: s,
            began: Instant::now(),
            output: out,
            last: String::new(),
            changed: Instant::now(),
        };
        let path = cap
            .output
            .as_ref()
            .map(|p| p.to_string_lossy().to_string())
            .unwrap_or_default();
        cap.session = Some(launch(
            &exe(),
            &cap.dir,
            &args,
            &filter,
            c.fps,
            c.rate,
            cpu,
            test,
            &path,
        )?);
        if !test {
            cap.streams = audio::attach(cap.session.as_ref().unwrap(), c)?
        }
        Ok(cap)
    }
    fn failed(&mut self) -> bool {
        let s = self.session.as_mut().unwrap();
        s.stop.load(Ordering::Acquire) || !matches!(s.child.try_wait(), Ok(None))
    }
    fn stop(&mut self) -> bool {
        self.streams.clear();
        let finish = self.output.is_some();
        self.session.take().is_some_and(|s| s.finish(finish) == 0)
    }
}
impl Drop for Capture {
    fn drop(&mut self) {
        self.stop();
        if !self.dir.as_os_str().is_empty() {
            let _ = fs::remove_dir_all(&self.dir);
        }
    }
}
#[derive(Default, Clone)]
pub struct Status {
    pub active: bool,
    pub seconds: usize,
    pub recording: Option<usize>,
    pub msg: String,
    pub busy: bool,
}
pub enum Action {
    Upgrade(Result<PathBuf>),
    Key(usize, Config),
    Quit,
}
#[derive(Default)]
struct Buffer {
    current: Option<Capture>,
    history: Vec<PathBuf>,
    dirs: Vec<PathBuf>,
    tries: usize,
    resume: Option<Instant>,
    announced: bool,
}
impl Drop for Buffer {
    fn drop(&mut self) {
        for d in &self.dirs {
            let _ = fs::remove_dir_all(d);
        }
    }
}
impl Buffer {
    fn snapshot(&mut self, c: &Config) -> Result<Vec<PathBuf>> {
        let Some(x) = &mut self.current else {
            return Ok(self.history.clone());
        };
        let (n, names) = replay::scan(&x.dir, c.minutes * 60, self.history.len(), "")?;
        for p in self.history.drain(..self.history.len() - n) {
            let _ = fs::remove_file(p);
        }
        self.dirs.retain(|d| {
            if self.history.iter().any(|p| p.parent() == Some(d.as_path())) {
                true
            } else {
                fs::remove_dir_all(d).is_err()
            }
        });
        if let Some(last) = names.last() {
            if x.last != *last {
                x.last = last.clone();
                x.changed = Instant::now();
            }
        }
        Ok(self
            .history
            .iter()
            .cloned()
            .chain(names.into_iter().map(|f| x.dir.join(f)))
            .collect())
    }
    fn reconnect(&mut self, c: &Config) -> Result<()> {
        if let Some(x) = &mut self.current {
            x.stop();
        }
        self.history = self.snapshot(c)?;
        if let Some(mut cap) = self.current.take() {
            self.dirs.push(std::mem::take(&mut cap.dir))
        }
        self.tries += 1;
        if self.tries > 8 {
            return Err(err(
                "Не удалось восстановить захват. Проверьте экран, звук и камеры.",
            ));
        }
        self.resume = Some(Instant::now() + Duration::from_millis(1100));
        Ok(())
    }
    fn tick(&mut self, c: &Config) -> Result<usize> {
        if low_space(&storage()) {
            return Err(err("На диске буфера осталось меньше 512 МБ"));
        }
        if let Some(at) = self.resume {
            if Instant::now() >= at {
                match Capture::start(c, None, self.tries, false) {
                    Ok(x) => {
                        self.current = Some(x);
                        self.resume = None
                    }
                    Err(_) => self.reconnect(c)?,
                }
            }
            return Ok(self.history.len().min(c.minutes * 60));
        }
        let files = self.snapshot(c)?;
        if let Some(x) = &mut self.current {
            if x.began.elapsed().as_secs() > 15 {
                self.tries = 0
            }
            if x.failed()
                || x.changed.elapsed().as_secs() > 10
                || target(c).ok().as_ref() != Some(&x.screen)
            {
                self.reconnect(c)?;
            }
        }
        Ok(files.len().min(c.minutes * 60))
    }
    fn wait_for_boundary(&mut self, c: &Config) -> Result<()> {
        if self.current.is_none() {
            return Ok(());
        }
        let prev = self.snapshot(c)?.last().cloned();
        let now = Instant::now();
        while now.elapsed() < Duration::from_millis(1400) {
            thread::sleep(Duration::from_millis(65));
            if self.snapshot(c)?.last() != prev.as_ref() {
                break;
            }
        }
        Ok(())
    }
    fn save_clip(&mut self, c: &Config) -> Result<usize> {
        let files = self.snapshot(c)?;
        let tail = &files[files.len().saturating_sub(c.minutes * 60)..];
        if tail.is_empty() {
            return Err(err("Ещё нет полных фрагментов"));
        }
        fs::create_dir_all(&c.folder)?;
        let groups = tail.chunk_by(|x, y| x.parent() == y.parent());
        let prefix = stamp();
        for (i, g) in groups.enumerate() {
            let names = g
                .iter()
                .map(|p| p.file_name().unwrap().to_string_lossy())
                .collect::<Vec<_>>()
                .join("\n");
            let suffix = if tail[0].parent() != tail.last().unwrap().parent() {
                format!("-{:02}", i + 1)
            } else {
                String::new()
            };
            replay::save(
                &exe(),
                g[0].parent().unwrap(),
                &names,
                &c.folder.join(format!("Replay-{prefix}{suffix}.mp4")),
            )?;
        }
        for p in &files {
            let _ = fs::remove_file(p);
        }
        self.history.clear();
        for d in self.dirs.drain(..) {
            let _ = fs::remove_dir_all(d);
        }
        Ok(tail.len())
    }
}
pub fn worker(rx: mpsc::Receiver<Action>, state: Arc<Mutex<Status>>, ctx: egui::Context) {
    let mut buffer: Option<Buffer> = None;
    let mut manual: Option<Capture> = None;
    let mut cfg = Config::load();
    let mut check = Instant::now();
    let mut st = Status::default();
    let notify = |s: &mut Status, msg: String, sound: bool| {
        s.msg = msg;
        os::notice(&s.msg, sound);
    };
    loop {
        match rx.recv_timeout(Duration::from_millis(220)) {
            Ok(Action::Quit) | Err(mpsc::RecvTimeoutError::Disconnected) => break,
            Ok(Action::Upgrade(result)) => {
                match result {
                    Err(e) => notify(&mut st, e.to_string(), false),
                    Ok(file) if buffer.is_some() || manual.is_some() => {
                        let _ = fs::remove_file(file);
                        notify(&mut st, "Остановите запись перед обновлением".into(), false);
                    }
                    Ok(file) => {
                        let folder = std::env::current_dir().unwrap();
                        if Command::new(&file)
                            .raw_arg(format!("/D={}", folder.display()))
                            .spawn()
                            .is_ok()
                        {
                            os::QUIT.store(true, Ordering::Release);
                            os::show();
                            break;
                        } else {
                            notify(&mut st, "Не удалось открыть установщик".into(), false);
                        }
                    }
                }
                check = Instant::now();
            }
            Ok(Action::Key(i, c)) => {
                st.busy = true;
                *state.lock().unwrap() = st.clone();
                ctx.request_repaint();
                let result = (|| -> Result<()> {
                    match i {
                        0 => {
                            if buffer.take().is_some() {
                                st.seconds = 0;
                                notify(&mut st, "Буфер выключен".into(), false)
                            } else {
                                cfg = c;
                                let x = Capture::start(&cfg, None, 0, false)?;
                                let mut b = Buffer::default();
                                b.current = Some(x);
                                buffer = Some(b);
                                st.msg = "Запуск буфера…".into();
                            }
                        }
                        1 => {
                            if let Some(b) = buffer.as_mut() {
                                b.wait_for_boundary(&cfg)?;
                            }
                            let n = buffer
                                .as_mut()
                                .ok_or_else(|| err("Включите буфер"))?
                                .save_clip(&cfg)?;
                            st.seconds = 0;
                            notify(&mut st, format!("Откат сохранён  •  {}", clock(n)), true);
                        }
                        2 if manual.is_none() => {
                            fs::create_dir_all(&c.folder)?;
                            manual = Some(Capture::start(
                                &c,
                                Some(c.folder.join(format!("Record-{}.mp4", stamp()))),
                                0,
                                false,
                            )?);
                            st.msg = "Идёт запись".into();
                        }
                        3 => {
                            if let Some(mut m) = manual.take() {
                                let ok = m.stop()
                                    && m.output
                                        .as_ref()
                                        .unwrap()
                                        .metadata()
                                        .is_ok_and(|s| s.len() > 1500);
                                notify(
                                    &mut st,
                                    if ok {
                                        "Запись сохранена"
                                    } else {
                                        "Запись прервана"
                                    }
                                    .into(),
                                    false,
                                );
                            }
                        }
                        _ => {}
                    }
                    Ok(())
                })();
                if let Err(e) = result {
                    notify(&mut st, e.to_string(), false)
                }
                st.busy = false;
                check = Instant::now()
            }
            Err(_) => {}
        }
        if Instant::now() < check {
            continue;
        }
        check = Instant::now() + Duration::from_millis(410);
        if let Some(b) = &mut buffer {
            match b.tick(&cfg) {
                Ok(n) => {
                    st.seconds = n;
                    if b.resume.is_some() {
                        st.msg = "Восстановление захвата…".into()
                    } else if n > 0 && !b.announced {
                        b.announced = true;
                        notify(&mut st, "Буфер включён".into(), false)
                    } else if n > 0 && st.msg.starts_with("Восстановление") {
                        st.msg = "Захват восстановлен".into()
                    }
                }
                Err(e) => {
                    buffer = None;
                    notify(&mut st, e.to_string(), false)
                }
            }
        }
        if manual.as_mut().is_some_and(|x| {
            x.failed()
                || x.output
                    .as_ref()
                    .and_then(|p| p.parent())
                    .is_some_and(low_space)
        }) {
            manual = None;
            notify(
                &mut st,
                "Запись прервана. Проверьте устройства.".into(),
                false,
            )
        }
        st.active = buffer.is_some();
        st.recording = manual
            .as_ref()
            .map(|m| m.began.elapsed().as_secs() as usize);
        let mut prev = state.lock().unwrap();
        if prev.msg != st.msg
            || prev.active != st.active
            || prev.recording != st.recording
            || prev.seconds != st.seconds
            || prev.busy != st.busy
        {
            *prev = st.clone();
            ctx.request_repaint();
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn smoke() {
        let mut cfg = Config::load();
        cfg.folder = std::env::current_dir()
            .unwrap()
            .join("checks")
            .join(stamp());
        cfg.cameras = vec!["Synthetic A".into(), "Synthetic B".into()];
        cfg.hd = false;
        cfg.rate = 8;
        cfg.fps = 30;
        let mut b = Buffer::default();
        b.current = Some(Capture::start(&cfg, None, 0, true).unwrap());
        thread::sleep(Duration::from_secs(5));
        let n = b.save_clip(&cfg).unwrap();
        assert!(n >= 2);
        let next = b.snapshot(&cfg).unwrap();
        assert!(next.len() < n);
        drop(b);
        cfg.hd = true;
        cfg.fps = 60;
        cfg.cameras.clear();
        let output = cfg.folder.join("Запись.mp4");
        let mut m = Capture::start(&cfg, Some(output.clone()), 2, true).unwrap();
        thread::sleep(Duration::from_secs(3));
        assert!(m.stop());
        assert!(fs::metadata(output).unwrap().len() > 10000);
        println!(
            "clips={}, NVENC={}, seconds={n}",
            cfg.folder.display(),
            nvenc()
        );
    }
    #[test]
    fn enumerate_only() {
        let cfg = Config::load();
        let devices = audio::devices();
        println!(
            "screens={}, cameras={}, audio={}, selected outputs={}, found={}, mic matched={}",
            screens().len(),
            cameras().len(),
            devices.len(),
            cfg.outputs.len(),
            devices
                .iter()
                .filter(|d| cfg.outputs.contains(&d.0))
                .count(),
            devices.iter().any(|d| d.0 == cfg.mic && d.2)
        );
        assert!(target(&cfg).is_ok());
    }
}

fn low_space(path: &Path) -> bool {
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    extern "system" {
        fn GetDiskFreeSpaceExW(p: *const u16, n: *mut u64, total: *mut u64, free: *mut u64) -> i32;
    }
    let name = path
        .as_os_str()
        .encode_wide()
        .chain([0])
        .collect::<Vec<_>>();
    let mut n = 0;
    unsafe {
        GetDiskFreeSpaceExW(
            name.as_ptr(),
            &mut n,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
        ) != 0
            && n < 512 * 1024 * 1024
    }
}
