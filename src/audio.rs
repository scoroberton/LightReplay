use super::*;
use std::{collections::VecDeque, sync::atomic::AtomicU32};
static GAIN: AtomicU32 = AtomicU32::new(74);

pub fn gain(percent: u32) {
    GAIN.store(percent.min(100), Ordering::Relaxed)
}
pub struct Track {
    channels: usize,
    frames: usize,
    mic: bool,
    q: VecDeque<f32>,
}
impl Track {
    fn push(&mut self, bytes: &[u8]) {
        self.q.extend(
            bytes
                .chunks_exact(4)
                .map(|p| f32::from_le_bytes(p.try_into().unwrap())),
        );
        let excess = self
            .q
            .len()
            .saturating_sub(self.frames * self.channels * 30);
        self.q.drain(..excess);
    }
    pub fn mix(&mut self, out: &mut [f32; 1920]) {
        let gain = if self.mic {
            1.
        } else {
            GAIN.load(Ordering::Relaxed) as f32 / 100.
        };
        let c = self.channels;
        let count = self.frames * c;
        if self.q.len() < count {
            return;
        }
        let data = &self.q.make_contiguous()[..count];
        for i in 0..960 {
            let a = i * self.frames / 960;
            let b = ((i + 1) * self.frames / 960).max(a + 1);
            for p in data[a * c..b * c].chunks_exact(c) {
                let mut l = p[0];
                let mut r = p[1.min(c - 1)];
                if c >= 6 {
                    let m = 0.707 * p[2] + 0.25 * p[3];
                    l += m + 0.55 * p[4];
                    r += m + 0.55 * p[5];
                }
                if c >= 8 {
                    l += 0.55 * p[6];
                    r += 0.55 * p[7];
                }
                out[2 * i] += l * gain / (b - a) as f32;
                out[2 * i + 1] += r * gain / (b - a) as f32;
            }
        }
        self.q.drain(..count);
    }
}
#[test]
fn mix_mono() {
    let mut t = Track {
        channels: 1,
        frames: 882,
        mic: true,
        q: VecDeque::new(),
    };
    t.push(&0.5f32.to_le_bytes().repeat(882 * 32));
    assert_eq!(t.q.len(), 882 * 30);
    let mut out = [0.; 1920];
    t.mix(&mut out);
    assert!(out.iter().all(|v| *v == 0.5));
}

use cpal::traits::{DeviceTrait, HostTrait, StreamTrait};
pub fn devices() -> Vec<(String, String, bool)> {
    let Ok(ds) = cpal::default_host().devices() else {
        return vec![];
    };
    ds.filter_map(|d| {
        Some((
            d.id().ok()?.1,
            d.description().ok()?.name().to_owned(),
            d.supports_input(),
        ))
    })
    .collect()
}
pub fn attach(session: &Session, c: &Config) -> Result<Vec<cpal::Stream>> {
    let mut streams = vec![];
    let host = cpal::default_host();
    let devices = host
        .devices()
        .map_err(io::Error::other)?
        .collect::<Vec<_>>();
    for id in c
        .outputs
        .iter()
        .chain(Some(&c.mic))
        .filter(|x| !x.is_empty())
    {
        let mic = *id == c.mic;
        let dev = devices
            .iter()
            .find(|d| d.id().is_ok_and(|s| s.1 == *id))
            .ok_or_else(|| err("Устройство звука отключено. Проверьте раздел «Звук»."))?;
        let cfg = if mic {
            dev.default_input_config()
        } else {
            dev.default_output_config()
        }
        .map_err(io::Error::other)?;
        let tracks = session.tracks.clone();
        let fmt = cfg.sample_format();
        let cfg = cfg.config();
        let index = {
            let mut t = tracks.lock().unwrap();
            let i = t.len();
            t.push(Track {
                channels: cfg.channels as usize,
                frames: cfg.sample_rate as usize / 50,
                mic,
                q: VecDeque::new(),
            });
            i
        };
        let flag = session.stop.clone();
        let stream = dev
            .build_input_stream_raw(
                &cfg,
                fmt,
                move |data, _| {
                    if let Ok(mut mix) = tracks.lock() {
                        let track = &mut mix[index];
                        match fmt {
                            cpal::SampleFormat::F32 => track.push(data.bytes()),
                            cpal::SampleFormat::I16 => {
                                let samples = data
                                    .bytes()
                                    .chunks_exact(2)
                                    .flat_map(|b| {
                                        (i16::from_le_bytes([b[0], b[1]]) as f32 / 32768.)
                                            .to_le_bytes()
                                    })
                                    .collect::<Vec<_>>();
                                track.push(&samples);
                            }
                            _ => {}
                        }
                    }
                },
                move |_| flag.store(true, Ordering::Release),
                None,
            )
            .map_err(io::Error::other)?;
        if !matches!(fmt, cpal::SampleFormat::F32 | cpal::SampleFormat::I16) {
            return Err(err("Не поддерживается формат звука"));
        }
        stream.play().map_err(io::Error::other)?;
        streams.push(stream);
    }
    Ok(streams)
}
