use super::*;
use std::{
    ptr::{null, null_mut},
    sync::{atomic::AtomicIsize, OnceLock},
};
use windows_sys::Win32::{
    Foundation::*,
    Media::Audio::*,
    System::{LibraryLoader::GetModuleHandleW, Threading::CreateMutexW},
    UI::{Input::KeyboardAndMouse::*, Shell::*, WindowsAndMessaging::*},
};
pub const TITLE: &str = "LightReplay  •  Rust";
static HWND_TRAY: AtomicIsize = AtomicIsize::new(0);
static CTX: OnceLock<egui::Context> = OnceLock::new();
pub static QUIT: AtomicBool = AtomicBool::new(false);
fn w(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}
fn window() -> HWND {
    unsafe { FindWindowW(null(), w(TITLE).as_ptr()) }
}
pub fn show() {
    unsafe {
        let h = window();
        if !h.is_null() {
            ShowWindow(h, SW_RESTORE);
            SetForegroundWindow(h);
        }
        if let Some(ctx) = CTX.get() {
            ctx.request_repaint();
        }
    }
}
pub fn first() -> bool {
    unsafe {
        let lock = CreateMutexW(null(), 0, w("LightReplayNativeBeta_2026").as_ptr());
        if lock.is_null() || GetLastError() == ERROR_ALREADY_EXISTS {
            show();
            return false;
        }
        true
    }
}
pub fn opacity(v: u32) {
    unsafe {
        let h = window();
        if !h.is_null() {
            let style = GetWindowLongW(h, GWL_EXSTYLE);
            if v == 100 {
                SetWindowLongW(h, GWL_EXSTYLE, style & !(WS_EX_LAYERED as i32));
            } else {
                SetWindowLongW(h, GWL_EXSTYLE, style | WS_EX_LAYERED as i32);
                SetLayeredWindowAttributes(h, 0, (v * 255 / 100) as u8, LWA_ALPHA);
            }
        }
    }
}
fn tray_data() -> NOTIFYICONDATAW {
    unsafe {
        let mut d: NOTIFYICONDATAW = std::mem::zeroed();
        d.cbSize = std::mem::size_of_val(&d) as u32;
        d.hWnd = HWND_TRAY.load(Ordering::Acquire) as HWND;
        d.uID = 1;
        d
    }
}
pub fn notice(msg: &str, sound: bool) {
    unsafe {
        if sound {
            PlaySoundW(
                w("Confirm.wav").as_ptr(),
                null_mut(),
                SND_FILENAME | SND_ASYNC | SND_NODEFAULT,
            );
        }
        let mut d = tray_data();
        d.uFlags = NIF_INFO;
        d.dwInfoFlags = NIIF_INFO | NIIF_NOSOUND;
        for (a, b) in d.szInfoTitle.iter_mut().zip(w("LightReplay")) {
            *a = b
        }
        for (a, b) in d.szInfo.iter_mut().take(254).zip(w(msg)) {
            *a = b
        }
        Shell_NotifyIconW(NIM_MODIFY, &d);
    }
}
unsafe extern "system" fn proc(h: HWND, msg: u32, a: WPARAM, b: LPARAM) -> LRESULT {
    if msg == WM_APP + 3 {
        match b as u32 {
            WM_LBUTTONUP | NIN_BALLOONUSERCLICK => show(),
            WM_RBUTTONUP => {
                let menu = CreatePopupMenu();
                AppendMenuW(menu, MF_STRING, 1, w("Открыть").as_ptr());
                AppendMenuW(menu, MF_STRING, 2, w("Выход").as_ptr());
                let mut p: POINT = std::mem::zeroed();
                GetCursorPos(&mut p);
                SetForegroundWindow(h);
                let item = TrackPopupMenu(menu, TPM_RETURNCMD, p.x, p.y, 0, h, null());
                DestroyMenu(menu);
                if item == 1 {
                    show()
                } else if item == 2 {
                    QUIT.store(true, Ordering::Release);
                    show();
                }
            }
            _ => {}
        }
        return 0;
    }
    if msg == WM_DESTROY {
        Shell_NotifyIconW(NIM_DELETE, &tray_data());
        PostQuitMessage(0);
        return 0;
    }
    DefWindowProcW(h, msg, a, b)
}
pub fn tray(ctx: egui::Context) {
    let _ = CTX.set(ctx);
    thread::spawn(|| unsafe {
        let class = w("LightReplayNativeTray");
        let module = GetModuleHandleW(null());
        let mut wc: WNDCLASSW = std::mem::zeroed();
        wc.hInstance = module;
        wc.lpfnWndProc = Some(proc);
        wc.lpszClassName = class.as_ptr();
        RegisterClassW(&wc);
        let h = CreateWindowExW(
            0,
            class.as_ptr(),
            null(),
            0,
            0,
            0,
            0,
            0,
            null_mut(),
            null_mut(),
            module,
            null(),
        );
        HWND_TRAY.store(h as isize, Ordering::Release);
        let mut data = tray_data();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        data.uCallbackMessage = WM_APP + 3;
        data.hIcon = LoadIconW(module, 1usize as _);
        if data.hIcon.is_null() {
            data.hIcon = LoadIconW(null_mut(), IDI_APPLICATION)
        }
        for (a, b) in data.szTip.iter_mut().zip(w(TITLE)) {
            *a = b
        }
        Shell_NotifyIconW(NIM_ADD, &data);
        let mut msg: MSG = std::mem::zeroed();
        while GetMessageW(&mut msg, null_mut(), 0, 0) > 0 {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    });
}
pub fn remove_tray() {
    unsafe {
        Shell_NotifyIconW(NIM_DELETE, &tray_data());
    }
}
fn down(k: u32) -> bool {
    unsafe { GetAsyncKeyState(k as i32) < 0 }
}
pub fn key_name(v: u32) -> String {
    let mut s = String::new();
    for (mask, p) in [
        (131072, "Ctrl + "),
        (65536, "Shift + "),
        (262144, "Alt + "),
        (524288, "Win + "),
    ] {
        if v & mask != 0 {
            s += p
        }
    }
    let key = v & 255;
    let name = match key {
        36 => "Home".into(),
        35 => "End".into(),
        45 => "Insert".into(),
        46 => "Delete".into(),
        33 => "Page Up".into(),
        34 => "Page Down".into(),
        112..=135 => format!("F{}", key - 111),
        48..=57 | 65..=90 => (key as u8 as char).to_string(),
        _ => unsafe {
            let mut buf = [0u16; 64];
            let n = GetKeyNameTextW(
                (MapVirtualKeyW(key, MAPVK_VK_TO_VSC) << 16) as i32,
                buf.as_mut_ptr(),
                64,
            );
            if n > 0 {
                String::from_utf16_lossy(&buf[..n as usize])
            } else {
                format!("VK {key}")
            }
        },
    };
    s + &name
}
pub struct Bind {
    pub keys: [u32; 4],
    pub edit: Option<usize>,
    pub changed: bool,
}
pub fn keys(shared: Arc<Mutex<Bind>>, ctx: egui::Context, sender: mpsc::Sender<usize>) {
    thread::spawn(move || {
        let mut held = [false; 256];

        while !QUIT.load(Ordering::Relaxed) {
            if legacy_active() {
                thread::sleep(Duration::from_millis(350));
                continue;
            }
            {
                let mut bind = shared.lock().unwrap();
                let mods = 65536 * down(16) as u32
                    + 131072 * down(17) as u32
                    + 262144 * down(18) as u32
                    + 524288 * (down(91) || down(92)) as u32;
                let keys = bind.keys;
                let candidates: Vec<u32> = if bind.edit.is_some() {
                    (8..=254)
                        .filter(|k| !matches!(k,16..=18|91|92|160..=165))
                        .collect()
                } else {
                    keys.iter().map(|x| x & 255).collect()
                };
                for k in candidates {
                    let pressed = down(k);
                    let old = std::mem::replace(&mut held[k as usize], pressed);
                    if !pressed || old {
                        continue;
                    }
                    let code = k | mods;
                    if let Some(i) = bind.edit.take() {
                        if k != 27 {
                            if let Some(j) = keys.iter().position(|v| *v == code) {
                                bind.keys.swap(i, j)
                            } else {
                                bind.keys[i] = code
                            }
                            bind.changed = true;
                        }
                        ctx.request_repaint();
                        break;
                    } else if let Some(i) = keys.iter().position(|v| *v == code) {
                        let _ = sender.send(i);
                        ctx.request_repaint();
                    }
                }
            }
            thread::sleep(Duration::from_millis(12));
        }
    });
}
pub fn startup(set: Option<bool>) -> bool {
    use winreg::{enums::*, RegKey};
    let Ok(reg) = RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(
        r"Software\Microsoft\Windows\CurrentVersion\Run",
        KEY_READ | KEY_SET_VALUE,
    ) else {
        return false;
    };
    let cmd = format!("\"{}\"", std::env::current_exe().unwrap().display());
    if let Some(on) = set {
        if on {
            let _ = reg.set_value("LightReplay", &cmd);
        } else if reg.get_value::<String, _>("LightReplay").ok() == Some(cmd.clone()) {
            let _ = reg.delete_value("LightReplay");
        }
    }
    reg.get_value::<String, _>("LightReplay").ok() == Some(cmd)
}

pub fn legacy_active() -> bool {
    use windows_sys::Win32::System::Threading::OpenMutexW;
    unsafe {
        let h = OpenMutexW(0x00100000, 0, w("LightReplay_7B832F").as_ptr());
        if h.is_null() {
            return false;
        }
        CloseHandle(h);
        true
    }
}

pub static CLOSED: AtomicBool = AtomicBool::new(false);
pub static PREVIEW: Mutex<Option<Child>> = Mutex::new(None);
pub fn stop_preview() {
    if let Ok(mut slot) = PREVIEW.lock() {
        if let Some(mut p) = slot.take() {
            let _ = p.kill();
            let _ = p.wait();
        }
    }
}
unsafe extern "system" fn main_proc(
    h: HWND,
    msg: u32,
    a: WPARAM,
    b: LPARAM,
    id: usize,
    _: usize,
) -> LRESULT {
    // Minimized windows may not get another egui frame. Hide on the native UI thread.
    if (msg == WM_CLOSE || (msg == WM_SYSCOMMAND && (a & 0xfff0) == SC_CLOSE as usize))
        && !QUIT.load(Ordering::Acquire)
    {
        ShowWindow(h, SW_HIDE);
        CLOSED.store(true, Ordering::Release);
        stop_preview();
        return 0;
    }
    if msg == WM_NCDESTROY {
        RemoveWindowSubclass(h, Some(main_proc), id);
    }
    DefSubclassProc(h, msg, a, b)
}
pub fn install_close_handler() -> bool {
    unsafe {
        let h = window();
        !h.is_null() && SetWindowSubclass(h, Some(main_proc), 1, 0) != 0
    }
}
