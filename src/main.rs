#![windows_subsystem = "windows"]
include!("engine.rs");
use eframe::egui;
use std::{fs, path::PathBuf, sync::mpsc};
mod config;
use config::*;
mod audio;
mod capture;
mod os;
mod replay;
fn exe() -> String {
    if cfg!(test) {
        return Path::new(env!("CARGO_MANIFEST_DIR"))
            .join("ffmpeg.exe")
            .to_string_lossy()
            .into_owned();
    }
    std::env::current_exe()
        .unwrap()
        .with_file_name("ffmpeg.exe")
        .to_string_lossy()
        .into_owned()
}
fn clock(n: usize) -> String {
    format!("{:02}:{:02}", n / 60, n % 60)
}
mod ui;

fn main() {
    let _ = std::env::set_current_dir(std::env::current_exe().unwrap().parent().unwrap());
    if !os::first() {
        return;
    }
    let img = image::load_from_memory_with_format(
        include_bytes!("../LightReplay.ico"),
        image::ImageFormat::Ico,
    )
    .unwrap()
    .to_rgba8();
    let icon = egui::IconData {
        width: img.width(),
        height: img.height(),
        rgba: img.into_raw(),
    };
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_inner_size([526., 802.])
            .with_min_inner_size([480., 445.])
            .with_icon(icon)
            .with_title(os::TITLE),
        ..Default::default()
    };
    if let Err(e) = eframe::run_native(
        os::TITLE,
        options,
        Box::new(|cc| Ok(Box::new(ui::App::new(&cc.egui_ctx)))),
    ) {
        let _ = fs::write("startup-error.txt", e.to_string());
    }
}
mod updates;
