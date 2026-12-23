use super::*;
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
pub const DEFAULT_KEYS: [u32; 4] = [36, 122, 131192, 131193];
pub const RATES: [i32; 8] = [8, 12, 20, 30, 40, 60, 80, 100];
pub const MINUTES: [usize; 4] = [1, 2, 5, 20];
#[derive(Clone, Serialize, Deserialize, PartialEq)]
pub struct Config {
    pub minutes: usize,
    pub hd: bool,
    pub rate: i32,
    pub fps: i32,
    pub keys: [u32; 4],
    pub monitor: String,
    pub mic: String,
    pub outputs: Vec<String>,
    pub cameras: Vec<String>,
    pub layouts: BTreeMap<String, [i32; 9]>,
    pub volume: u32,
    pub opacity: u32,
    pub folder: PathBuf,
}
pub fn storage() -> PathBuf {
    if Path::new("D:\\").exists() {
        PathBuf::from("D:\\LightReplay")
    } else {
        PathBuf::from(std::env::var_os("USERPROFILE").unwrap_or_default())
            .join("Videos/LightReplay")
    }
}
fn lines(name: &str) -> Vec<String> {
    fs::read_to_string(name)
        .unwrap_or_default()
        .trim_start_matches('\u{feff}')
        .lines()
        .map(str::to_string)
        .collect()
}
fn num(v: &[String], i: usize, default: u32) -> u32 {
    v.get(i).and_then(|s| s.parse().ok()).unwrap_or(default)
}
impl Config {
    pub fn load() -> Self {
        if let Ok(bytes) = fs::read("settings.json") {
            if let Ok(c) = serde_json::from_slice::<Config>(&bytes) {
                if MINUTES.contains(&c.minutes)
                    && RATES.contains(&c.rate)
                    && [30, 60].contains(&c.fps)
                {
                    return c;
                }
            }
        }
        let v = lines("video.txt");
        let k = lines("options.txt");
        let r = lines("record-keys.txt");
        let p = lines("capture.txt");
        let mut layouts = BTreeMap::new();
        for l in lines("layout.txt") {
            use base64::Engine;
            let mut parts = l.split('|');
            if let Some(name) = parts
                .next()
                .and_then(|s| base64::engine::general_purpose::STANDARD.decode(s).ok())
                .and_then(|s| String::from_utf8(s).ok())
            {
                if let Ok(a) = parts
                    .filter_map(|s| s.parse::<i32>().ok())
                    .collect::<Vec<_>>()
                    .try_into()
                {
                    layouts.insert(name, a);
                }
            }
        }
        let default_output = || {
            use cpal::traits::{DeviceTrait, HostTrait};
            cpal::default_host()
                .default_output_device()
                .and_then(|d| d.id().ok())
                .map(|i| i.1)
                .into_iter()
                .collect()
        };
        Self {
            minutes: MINUTES[num(&v, 0, 2).min(3) as usize],
            hd: num(&v, 1, 0) == 1,
            rate: RATES[num(&v, 2, 1).min(7) as usize],
            fps: if num(&v, 3, 0) == 1 { 60 } else { 30 },
            keys: [
                num(&k, 0, 36),
                num(&k, 1, 122),
                num(&r, 0, 131192),
                num(&r, 1, 131193),
            ],
            monitor: p.first().cloned().unwrap_or_default(),
            mic: k.get(2).cloned().unwrap_or_default(),
            outputs: if k.is_empty() {
                default_output()
            } else {
                k.into_iter().skip(3).filter(|s| !s.is_empty()).collect()
            },
            opacity: num(&p, 1, 100).clamp(35, 100),
            volume: num(&p, 2, 74).min(100),
            cameras: p
                .into_iter()
                .skip(3)
                .filter(|x| !x.is_empty())
                .take(4)
                .collect(),
            layouts,
            folder: lines("folder.txt")
                .first()
                .map(PathBuf::from)
                .unwrap_or_else(storage),
        }
    }
    pub fn save(&self) -> Result<()> {
        fs::write("settings.tmp", serde_json::to_vec_pretty(self)?)?;
        fs::rename("settings.tmp", "settings.json")
    }
    pub fn layout(&self, i: usize) -> [i32; 9] {
        self.layouts.get(&self.cameras[i]).copied().unwrap_or([
            785 - i as i32 * 235,
            740,
            200,
            240,
            0,
            0,
            0,
            0,
            0,
        ])
    }
}
