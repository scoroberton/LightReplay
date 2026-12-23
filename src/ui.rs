use super::*;
use capture::{Action, Status};
use egui::{vec2, Color32 as C, Rect, RichText as T, Sense, Stroke, TextureHandle, Ui, Vec2};
const MINT: C = C::from_rgb(99, 234, 201);
const SOFT: C = C::from_rgb(180, 181, 212);
const VIOLET: C = C::from_rgb(114, 83, 225);
const LIGHT: C = C::from_rgb(196, 174, 255);
const PINK: C = C::from_rgb(255, 136, 157);
fn card(ui: &mut Ui, title: &str, body: impl FnOnce(&mut Ui)) {
    egui::Frame::new()
        .corner_radius(17)
        .inner_margin(16)
        .fill(C::from_rgba_unmultiplied(32, 32, 55, 218))
        .stroke(Stroke::new(1_f32, C::from_white_alpha(26)))
        .show(ui, |ui| {
            ui.set_width(ui.available_width());
            if !title.is_empty() {
                ui.label(T::new(title).size(17.).strong());
                ui.add_space(7.);
            }
            body(ui);
        });
    ui.add_space(5.);
}
fn btn(ui: &mut Ui, text: impl Into<String>, w: f32, fill: C) -> bool {
    ui.add_sized(
        [w, 35.],
        egui::Button::new(T::new(text).size(14.).strong().color(C::WHITE))
            .fill(fill)
            .corner_radius(10)
            .stroke(Stroke::new(1_f32, C::from_white_alpha(28))),
    )
    .clicked()
}
const DARK: C = C::from_rgb(54, 54, 82);
fn label(ui: &mut Ui, s: &str) {
    ui.label(T::new(s).size(13.).color(SOFT));
}
fn choices<Ty: PartialEq + Copy + std::fmt::Display>(ui: &mut Ui, x: &mut Ty, opts: &[Ty]) {
    ui.horizontal(|ui| {
        for &v in opts {
            ui.selectable_value(x, v, v.to_string());
        }
    });
}
fn texture(ctx: &egui::Context, path: &Path) -> Option<TextureHandle> {
    let img = image::open(path).ok()?.thumbnail(1600, 1800).to_rgba8();
    Some(ctx.load_texture(
        "bg",
        egui::ColorImage::from_rgba_unmultiplied(
            [img.width() as usize, img.height() as usize],
            &img,
        ),
        Default::default(),
    ))
}
struct Preview {
    pixels: Arc<Mutex<Option<Vec<u8>>>>,
    texture: Option<TextureHandle>,
}
impl Drop for Preview {
    fn drop(&mut self) {
        os::stop_preview();
    }
}
impl Preview {
    fn start(cam: &str, ctx: egui::Context) -> Result<Self> {
        let mut child=ff(&exe(),Path::new(".")).args(["-f","dshow","-i",&format!("video={cam}"),"-vf","fps=15,scale=480:270:force_original_aspect_ratio=decrease,pad=480:270:(ow-iw)/2:(oh-ih)/2","-pix_fmt","rgba","-f","rawvideo","pipe:1"]).stdout(Stdio::piped()).stderr(Stdio::null()).spawn()?;
        let mut stream = child.stdout.take().unwrap();
        *os::PREVIEW.lock().unwrap() = Some(child);
        let pixels = Arc::new(Mutex::new(None));
        let out = pixels.clone();
        thread::spawn(move || {
            use std::io::Read;
            loop {
                let mut buf = vec![0; 480 * 270 * 4];
                if stream.read_exact(&mut buf).is_err() {
                    break;
                }
                *out.lock().unwrap() = Some(buf);
                ctx.request_repaint();
            }
        });
        Ok(Self {
            pixels,
            texture: None,
        })
    }
}
pub struct App {
    cfg: Config,
    bind: Arc<Mutex<os::Bind>>,
    status: Arc<Mutex<Status>>,
    tx: mpsc::Sender<Action>,
    worker: Option<thread::JoinHandle<()>>,
    page: usize,
    devices: Vec<(String, String, bool)>,
    monitors: Vec<capture::Screen>,
    cameras: Vec<String>,
    selected: usize,
    preview: Option<Preview>,
    wall: Option<TextureHandle>,
    icon: TextureHandle,
    auto: bool,
    error: String,
    updates: crate::updates::Updates,
    initial: bool,
}
impl App {
    pub fn new(ctx: &egui::Context) -> Self {
        let mut style = (*ctx.style()).clone();
        style.visuals = egui::Visuals::dark();
        style.visuals.override_text_color = Some(C::from_rgb(242, 240, 255));
        style.visuals.selection.bg_fill = VIOLET;
        style.visuals.widgets.active.bg_fill = VIOLET;
        style.visuals.widgets.inactive.bg_fill = DARK;
        style.visuals.widgets.hovered.bg_fill = C::from_rgb(79, 71, 120);
        style.visuals.panel_fill = C::from_rgb(15, 15, 28);
        style.spacing.item_spacing = vec2(8., 7.);
        style.spacing.button_padding = vec2(10., 6.);
        style.spacing.interact_size.y = 26.;
        style.spacing.slider_width = 160.;
        for font in style.text_styles.values_mut() {
            font.size += 1.
        }
        ctx.set_style(style);
        let cfg = Config::load();
        audio::gain(cfg.volume);
        let bind = Arc::new(Mutex::new(os::Bind {
            keys: cfg.keys,
            edit: None,
            changed: false,
        }));
        let status = Arc::new(Mutex::new(Status::default()));
        let state = status.clone();
        let (tx, rx) = mpsc::channel();
        let cx = ctx.clone();
        let worker = thread::spawn(move || capture::worker(rx, state, cx));
        let (keys, events) = mpsc::channel();
        os::keys(bind.clone(), ctx.clone(), keys);
        os::tray(ctx.clone());
        let hot = tx.clone();
        thread::spawn(move || {
            while let Ok(i) = events.recv() {
                if hot.send(Action::Key(i, Config::load())).is_err() {
                    break;
                }
            }
        });
        let icon = image::load_from_memory_with_format(
            include_bytes!("../LightReplay.ico"),
            image::ImageFormat::Ico,
        )
        .unwrap()
        .to_rgba8();
        let icon = ctx.load_texture(
            "brand",
            egui::ColorImage::from_rgba_unmultiplied(
                [icon.width() as usize, icon.height() as usize],
                &icon,
            ),
            Default::default(),
        );
        Self {
            cfg,
            bind,
            status,
            tx,
            worker: Some(worker),
            page: 0,
            devices: audio::devices(),
            monitors: capture::screens(),
            cameras: vec![],
            selected: 0,
            preview: None,
            wall: texture(ctx, Path::new("wallpaper.png")),
            icon,
            auto: os::startup(None),
            error: String::new(),
            updates: crate::updates::Updates::new(ctx),
            initial: true,
        }
    }
    fn action(&mut self, i: usize) {
        self.preview = None;
        self.error.clear();
        let _ = self.tx.send(Action::Key(i, self.cfg.clone()));
    }
    fn home(&mut self, ui: &mut Ui, st: &Status) {
        for rec in [false, true] {
            let active = if rec {
                st.recording.is_some()
            } else {
                st.active
            };
            let color = if rec { PINK } else { MINT };
            card(ui, "", |ui| {
                ui.horizontal(|ui| {
                    ui.vertical(|ui| {
                        ui.label(
                            T::new(if rec {
                                "Запись экрана"
                            } else {
                                "Буфер откатов"
                            })
                            .size(18.)
                            .strong(),
                        );
                        ui.label(
                            T::new(if active {
                                if rec {
                                    "●  Запись идёт".into()
                                } else {
                                    format!("●  Включён   /   {} мин", self.cfg.minutes)
                                }
                            } else if rec {
                                "Остановлена".into()
                            } else {
                                format!("Выключен   /   {} мин", self.cfg.minutes)
                            })
                            .color(if active { color } else { SOFT })
                            .size(13.),
                        );
                    });
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        ui.label(
                            T::new(clock(if rec {
                                st.recording.unwrap_or(0)
                            } else {
                                st.seconds
                            }))
                            .monospace()
                            .strong()
                            .size(32.)
                            .color(if active {
                                color
                            } else {
                                LIGHT
                            }),
                        );
                    });
                });
                ui.add_space(3.);
                ui.columns(2, |cols| {
                    for (j, col) in cols.iter_mut().enumerate() {
                        let i = if rec { j + 2 } else { j };
                        let enabled = match i {
                            1 | 3 => active,
                            2 => !active,
                            _ => true,
                        };
                        let text = match i {
                            0 if active => "Выключить буфер",
                            0 => "Включить буфер",
                            1 => "Сохранить откат",
                            2 => "Начать запись",
                            _ => "Завершить запись",
                        };
                        col.add_enabled_ui(enabled && !st.busy, |u| {
                            if btn(
                                u,
                                text,
                                u.available_width(),
                                if (j == 0 && !active) || (j == 1 && active) {
                                    if rec {
                                        C::from_rgb(159, 64, 100)
                                    } else {
                                        VIOLET
                                    }
                                } else {
                                    DARK
                                },
                            ) {
                                self.action(i)
                            }
                        });
                        col.vertical_centered(|u| {
                            label(u, &os::key_name(self.cfg.keys[i]));
                        });
                    }
                });
            });
        }
        card(ui, "Видео", |ui| {
            ui.add_enabled_ui(!st.active && st.recording.is_none() && !st.busy, |ui| {
                ui.horizontal(|ui| {
                    ui.label("Откат, мин");
                    choices(ui, &mut self.cfg.minutes, &MINUTES);
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |u| {
                        if u.small_button("Сброс").clicked() {
                            self.cfg.minutes = 5;
                            self.cfg.rate = 12;
                            self.cfg.fps = 30;
                            self.cfg.hd = false;
                        }
                    });
                });
                ui.horizontal(|ui| {
                    ui.label("Размер");
                    ui.selectable_value(&mut self.cfg.hd, false, "Как на экране");
                    ui.selectable_value(&mut self.cfg.hd, true, "1920 × 1080");
                });
                ui.horizontal(|ui| {
                    ui.label("FPS");
                    choices(ui, &mut self.cfg.fps, &[30, 60]);
                    ui.separator();
                    ui.label("Мбит/с");
                    egui::ComboBox::from_id_salt("rate")
                        .width(80.)
                        .selected_text(self.cfg.rate.to_string())
                        .show_ui(ui, |ui| {
                            for v in RATES {
                                ui.selectable_value(&mut self.cfg.rate, v, v.to_string());
                            }
                        });
                });
            });
        });
        card(ui, "", |ui| {
            ui.horizontal(|ui| {
                if ui.button("Папка клипов").clicked() {
                    let _ = fs::create_dir_all(&self.cfg.folder);
                    let _ = Command::new("explorer.exe").arg(&self.cfg.folder).spawn();
                }
                if ui.button("Изменить").clicked() {
                    if let Some(path) = rfd::FileDialog::new()
                        .set_directory(&self.cfg.folder)
                        .pick_folder()
                    {
                        if !path
                            .components()
                            .any(|c| c.as_os_str().to_string_lossy().starts_with(".buffer-"))
                        {
                            self.cfg.folder = path;
                        }
                    }
                }
            });
            label(ui, &self.cfg.folder.display().to_string());
        });
    }
    fn sound(&mut self, ui: &mut Ui, locked: bool) {
        card(ui, "Звук рабочего стола", |ui| {
            label(ui, "Выберите выходы для игры, браузера и голосового чата.");
            ui.horizontal(|ui| {
                ui.label("Громкость");
                ui.add(egui::Slider::new(&mut self.cfg.volume, 0..=100).suffix(" %"));
            });
            ui.add_enabled_ui(!locked, |ui| {
                ui.horizontal(|ui| {
                    if ui.button("Все выходы").clicked() {
                        self.cfg.outputs = self
                            .devices
                            .iter()
                            .filter(|x| !x.2)
                            .map(|x| x.0.clone())
                            .collect();
                    }
                    if ui.button("Снять выбор").clicked() {
                        self.cfg.outputs.clear();
                    }
                    if ui.button("Обновить").clicked() {
                        self.devices = audio::devices();
                    }
                });
                for (id, name, _) in self.devices.iter().filter(|x| !x.2) {
                    let mut on = self.cfg.outputs.contains(id);
                    if ui.checkbox(&mut on, name).changed() {
                        if on {
                            self.cfg.outputs.push(id.clone())
                        } else {
                            self.cfg.outputs.retain(|d| d != id)
                        }
                    }
                }
                if self
                    .cfg
                    .outputs
                    .iter()
                    .any(|id| !self.devices.iter().any(|d| &d.0 == id))
                {
                    if ui.button("Убрать недоступные выходы").clicked() {
                        self.cfg
                            .outputs
                            .retain(|id| self.devices.iter().any(|d| &d.0 == id))
                    }
                }
            });
        });
        card(ui, "Микрофон", |ui| {
            ui.add_enabled_ui(!locked, |ui| {
                ui.radio_value(&mut self.cfg.mic, String::new(), "Выключен");
                for (id, name, _) in self.devices.iter().filter(|x| x.2) {
                    ui.radio_value(&mut self.cfg.mic, id.clone(), name);
                }
            });
        });
    }
    fn settings(&mut self, ui: &mut Ui) {
        for i in [0usize, 2] {
            card(
                ui,
                if i == 0 {
                    "Клавиши откатов"
                } else {
                    "Клавиши записи"
                },
                |ui| {
                    let mut b = self.bind.lock().unwrap();
                    for j in i..i + 2 {
                        ui.horizontal(|ui| {
                            ui.add_sized(
                                [200., 32.],
                                egui::Label::new(
                                    [
                                        "Буфер вкл. / выкл.",
                                        "Сохранить откат",
                                        "Начать запись",
                                        "Завершить запись",
                                    ][j],
                                ),
                            );
                            if btn(
                                ui,
                                if b.edit == Some(j) {
                                    "Нажмите клавишу".into()
                                } else {
                                    os::key_name(b.keys[j])
                                },
                                185.,
                                DARK,
                            ) {
                                b.edit = Some(j);
                            }
                        });
                    }
                    if ui.small_button("Сбросить клавиши").clicked() {
                        for j in i..i + 2 {
                            if let Some(k) = b.keys.iter().position(|v| *v == DEFAULT_KEYS[j]) {
                                b.keys.swap(j, k)
                            } else {
                                b.keys[j] = DEFAULT_KEYS[j]
                            }
                        }
                        b.edit = None;
                        b.changed = true;
                    }
                },
            );
        }
        card(ui, "Оформление", |ui| {
            ui.horizontal(|ui| {
                if ui.button("Выбрать фон").clicked() {
                    if let Some(p) = rfd::FileDialog::new()
                        .add_filter("Изображения", &["jpg", "png", "jpeg", "webp", "bmp", "gif"])
                        .pick_file()
                    {
                        match image::open(p)
                            .and_then(|i| i.thumbnail(1800, 1800).save("wallpaper.png"))
                        {
                            Ok(_) => self.wall = texture(ui.ctx(), Path::new("wallpaper.png")),
                            Err(e) => self.error = e.to_string(),
                        }
                    }
                }
                if ui.button("Сбросить фон").clicked() {
                    self.wall = None;
                    let _ = fs::remove_file("wallpaper.png");
                }
            });
            ui.horizontal(|ui| {
                ui.label("Непрозрачность");
                ui.add(egui::Slider::new(&mut self.cfg.opacity, 35..=100).suffix(" %"));
            });
            if ui.checkbox(&mut self.auto, "Запускать с Windows").changed() {
                self.auto = os::startup(Some(self.auto))
            }
            label(ui, "Захват включается только вручную.");
        });
    }
}
impl App {
    fn screen(&mut self, ui: &mut Ui) {
        card(ui, "Монитор", |ui| {
            ui.radio_value(&mut self.cfg.monitor, String::new(), "Основной монитор");
            for (i, m) in self.monitors.iter().enumerate() {
                ui.radio_value(
                    &mut self.cfg.monitor,
                    m.name.clone(),
                    format!("Экран {}     {} × {}", i + 1, m.w, m.h),
                );
            }
        });
        card(ui, "Веб-камеры", |ui| {
            ui.horizontal(|ui| {
                if ui.button("Обновить список").clicked() {
                    self.monitors = capture::screens();
                    self.cameras = capture::cameras();
                }
                if ui.button("Отключить все").clicked() {
                    self.cfg.cameras.clear();
                    self.preview = None;
                }
            });
            if self.cameras.is_empty() {
                label(ui, "Камеры не найдены. Проверьте подключение.");
            }
            for cam in &self.cameras {
                let mut on = self.cfg.cameras.contains(cam);
                if ui.checkbox(&mut on, cam).changed() {
                    self.preview = None;
                    if on && self.cfg.cameras.len() < 4 {
                        self.cfg.cameras.push(cam.clone());
                        self.selected = self.cfg.cameras.len() - 1
                    } else {
                        self.cfg.cameras.retain(|v| v != cam);
                    }
                }
            }
            if self.cfg.cameras.is_empty() {
                return;
            }
            self.selected = self.selected.min(self.cfg.cameras.len() - 1);
            ui.horizontal_wrapped(|ui| {
                for i in 0..self.cfg.cameras.len() {
                    if ui
                        .selectable_value(&mut self.selected, i, format!("Камера {}", i + 1))
                        .changed()
                    {
                        self.preview = None;
                    }
                }
            });
            let i = self.selected;
            let name = self.cfg.cameras[i].clone();
            let mut a = self.cfg.layout(i);
            ui.horizontal(|ui| {
                if ui
                    .button(if self.preview.is_some() {
                        "Выключить просмотр"
                    } else {
                        "Предпросмотр"
                    })
                    .clicked()
                {
                    if self.preview.is_some() {
                        self.preview = None
                    } else {
                        match Preview::start(&name, ui.ctx().clone()) {
                            Ok(p) => self.preview = Some(p),
                            Err(e) => self.error = e.to_string(),
                        }
                    }
                }
                if ui.button("Сброс").clicked() {
                    a = [785 - 235 * i as i32, 740, 200, 240, 0, 0, 0, 0, 0]
                }
            });
            if let Some(p) = &mut self.preview {
                if let Some(bytes) = p.pixels.lock().unwrap().take() {
                    let img = egui::ColorImage::from_rgba_unmultiplied([480, 270], &bytes);
                    if let Some(t) = &mut p.texture {
                        t.set(img, Default::default())
                    } else {
                        p.texture = Some(ui.ctx().load_texture("cam", img, Default::default()));
                    }
                }
                let ended = os::PREVIEW
                    .lock()
                    .unwrap()
                    .as_mut()
                    .is_none_or(|child| child.try_wait().ok().flatten().is_some());
                if ended {
                    self.error = "Не удалось открыть камеру".into();
                    self.preview = None;
                }
            }
            let ratio = if self.cfg.hd {
                16. / 9.
            } else {
                self.monitors
                    .iter()
                    .find(|m| self.cfg.monitor.is_empty() || self.cfg.monitor == m.name)
                    .map(|m| m.w as f32 / m.h as f32)
                    .unwrap_or(16. / 9.)
            };
            let w = ui.available_width().min(250. * ratio);
            let (r, _) = ui.allocate_exact_size(vec2(w, w / ratio), Sense::hover());
            ui.painter().rect_filled(r, 6, C::from_rgb(15, 15, 28));
            let unit = r.size() / 1000.;
            for j in 0..self.cfg.cameras.len() {
                let b = self.cfg.layout(j);
                let region = Rect::from_min_size(
                    r.min + unit * vec2(b[0] as f32, b[1] as f32),
                    unit * vec2(b[2] as f32, b[3] as f32),
                );
                ui.painter()
                    .rect_filled(region, 3, if j == i { VIOLET } else { DARK });
                if let Some(t) = self
                    .preview
                    .as_ref()
                    .and_then(|p| p.texture.as_ref())
                    .filter(|_| j == i)
                {
                    let mut uv = Rect::from_min_max(
                        egui::pos2(b[4] as f32 / 100., b[6] as f32 / 100.),
                        egui::pos2(1. - b[5] as f32 / 100., 1. - b[7] as f32 / 100.),
                    );
                    if b[8] == 1 {
                        std::mem::swap(&mut uv.min.x, &mut uv.max.x);
                    }
                    ui.painter().image(t.id(), region, uv, C::WHITE);
                } else {
                    ui.painter().text(
                        region.center(),
                        egui::Align2::CENTER_CENTER,
                        (j + 1).to_string(),
                        egui::FontId::proportional(14.),
                        C::WHITE,
                    );
                }
                if j == i {
                    let handle = Rect::from_center_size(region.max, Vec2::splat(14.));
                    let drag = ui.interact(region, ui.id().with("drag"), Sense::drag());
                    let resize = ui.interact(handle, ui.id().with("size"), Sense::drag());
                    ui.painter().circle_filled(handle.center(), 5., MINT);
                    if resize.dragged() {
                        let delta = resize.drag_delta() / unit;
                        a[2] = (a[2] + delta.x as i32).clamp(40, 1000 - a[0]);
                        a[3] = (a[3] + delta.y as i32).clamp(40, 1000 - a[1]);
                    } else if drag.dragged() {
                        let d = drag.drag_delta() / unit;
                        a[0] = (a[0] + d.x.round() as i32).clamp(0, 1000 - a[2]);
                        a[1] = (a[1] + d.y.round() as i32).clamp(0, 1000 - a[3]);
                    }
                }
            }
            label(ui, "Перетащите камеру или потяните за бирюзовую точку.");
            let mut flip = a[8] != 0;
            ui.checkbox(&mut flip, "Отразить по горизонтали");
            a[8] = flip as i32;
            ui.collapsing("Обрезка и размер", |ui| {
                for (j, text) in [
                    "Ширина",
                    "Высота",
                    "Слева, %",
                    "Справа, %",
                    "Сверху, %",
                    "Снизу, %",
                ]
                .iter()
                .enumerate()
                {
                    let range = if j < 2 { 40..=1000 - a[j] } else { 0..=45 };
                    ui.add(egui::Slider::new(&mut a[j + 2], range).text(*text));
                }
            });
            self.cfg.layouts.insert(name, a);
        });
    }
}
impl eframe::App for App {
    fn update(&mut self, ctx: &egui::Context, _: &mut eframe::Frame) {
        if std::env::args().any(|a| a == "--ui-check") {
            if self.initial {
                ctx.send_viewport_cmd(egui::ViewportCommand::Screenshot(Default::default()));
            }
            ctx.input(|i| {
                for e in &i.events {
                    if let egui::Event::Screenshot { image, .. } = e {
                        let data = image
                            .pixels
                            .iter()
                            .flat_map(|x| x.to_array())
                            .collect::<Vec<_>>();
                        let _ = image::save_buffer(
                            "checks/interface.png",
                            &data,
                            image.width() as u32,
                            image.height() as u32,
                            image::ColorType::Rgba8,
                        );
                        os::QUIT.store(true, Ordering::Release);
                    }
                }
            });
        }
        if os::QUIT.load(Ordering::Acquire) {
            ctx.send_viewport_cmd(egui::ViewportCommand::Close);
            return;
        }
        if self.initial {
            os::install_close_handler();
        }
        if os::CLOSED.swap(false, Ordering::AcqRel) {
            self.preview = None;
            self.bind.lock().unwrap().edit = None;
        }
        if ctx.input(|i| i.viewport().close_requested()) {
            self.preview = None;
            self.bind.lock().unwrap().edit = None;
            ctx.send_viewport_cmd(egui::ViewportCommand::CancelClose);
            ctx.send_viewport_cmd(egui::ViewportCommand::Visible(false));
        }
        let st = self.status.lock().unwrap().clone();
        let locked = st.active || st.recording.is_some() || st.busy;
        if locked {
            self.preview = None;
        }
        let before = self.cfg.clone();
        {
            let mut bind = self.bind.lock().unwrap();
            if bind.changed {
                self.cfg.keys = bind.keys;
                bind.changed = false;
            }
        }
        egui::CentralPanel::default()
            .frame(
                egui::Frame::new()
                    .fill(C::from_rgb(15, 15, 27))
                    .inner_margin(19),
            )
            .show(ctx, |ui| {
                let frame = ctx.screen_rect();
                if let Some(tex) = &self.wall {
                    let size = tex.size_vec2();
                    let extent = frame.size() / size;
                    let half = extent / extent.max_elem() * 0.5;
                    ui.painter().image(
                        tex.id(),
                        frame,
                        Rect::from_center_size(egui::pos2(0.5, 0.5), half * 2.),
                        C::WHITE,
                    );
                    ui.painter().rect_filled(frame, 0, C::from_black_alpha(120));
                } else {
                    let mut mesh = egui::Mesh::default();
                    let center = frame.right_top() + vec2(-90., 25.);
                    mesh.colored_vertex(center, C::from_rgb(77, 51, 154));
                    for i in 0..=72u32 {
                        let a = std::f32::consts::TAU * i as f32 / 72.;
                        mesh.colored_vertex(
                            center + vec2(a.cos(), a.sin()) * 540.,
                            C::from_rgb(15, 15, 27),
                        );
                        if i > 0 {
                            mesh.add_triangle(0, i, i + 1);
                        }
                    }
                    ui.painter().add(egui::Shape::mesh(mesh));
                }
                ui.horizontal(|ui| {
                    ui.image((self.icon.id(), Vec2::splat(43.)));
                    ui.vertical(|ui| {
                        ui.spacing_mut().item_spacing.y = 1.;
                        ui.label(T::new("LightReplay").size(23.).strong());
                        ui.label(
                            T::new(format!("RUST    /    v{}", crate::updates::VERSION))
                                .color(MINT)
                                .size(11.),
                        );
                    });
                    ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                        self.updates.button(ui, locked, &self.tx, &mut self.error)
                    });
                });
                ui.add_space(6.);
                ui.horizontal(|ui| {
                    let width = (ui.available_width() - 24.) / 4.;
                    for (i, t) in ["Запись", "Экран", "Звук", "Настройки"].iter().enumerate()
                    {
                        if btn(ui, *t, width, if self.page == i { VIOLET } else { DARK })
                            && self.page != i
                        {
                            self.preview = None;
                            self.page = i;
                            self.bind.lock().unwrap().edit = None;
                            if i == 1 {
                                self.monitors = capture::screens();
                                self.cameras = capture::cameras();
                            }
                            if i == 2 {
                                self.devices = audio::devices();
                            }
                        }
                    }
                });
                ui.add_space(3.);
                let info = if os::legacy_active() {
                    ctx.request_repaint_after(Duration::from_secs(1));
                    "Горячие клавиши станут доступны после выхода из старой версии"
                } else if !self.error.is_empty() {
                    self.error.as_str()
                } else if st.busy {
                    "Выполняется…"
                } else if st.msg.is_empty() {
                    "Готово к записи"
                } else {
                    st.msg.as_str()
                };
                ui.label(
                    T::new(info)
                        .color(if self.error.is_empty() { MINT } else { PINK })
                        .size(13.),
                );
                egui::ScrollArea::vertical()
                    .auto_shrink([false, false])
                    .show(ui, |ui| match self.page {
                        0 => self.home(ui, &st),
                        1 => {
                            if locked {
                                label(ui, "Для изменения экрана и камер остановите захват.");
                            }
                            ui.add_enabled_ui(!locked, |ui| self.screen(ui));
                        }
                        2 => self.sound(ui, locked),
                        _ => self.settings(ui),
                    });
            });
        if before.opacity != self.cfg.opacity || self.initial {
            os::opacity(self.cfg.opacity);
            self.initial = false;
        }
        if before != self.cfg {
            audio::gain(self.cfg.volume);
            if self.cfg.save().is_err() {
                self.error = "Не удалось сохранить настройки".into()
            }
        }
    }
}
impl Drop for App {
    fn drop(&mut self) {
        os::QUIT.store(true, Ordering::Release);
        self.preview = None;
        let _ = self.tx.send(Action::Quit);
        if let Some(w) = self.worker.take() {
            let _ = w.join();
        }
        os::remove_tray();
    }
}
