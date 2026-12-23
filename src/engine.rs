use std::{
    fs::File,
    io::{self, Write},
    os::windows::process::CommandExt,
    path::Path,
    process::{Child, Command, Stdio},
    sync::{
        atomic::{AtomicBool, Ordering},
        Arc, Mutex,
    },
    thread,
    time::{Duration, Instant},
};
type Result<T> = io::Result<T>;
fn err(msg: &str) -> io::Error {
    io::Error::other(msg)
}
fn ff(exe: &str, dir: &Path) -> Command {
    let mut c = Command::new(exe);
    c.current_dir(dir)
        .creation_flags(0x08000000)
        .args(["-hide_banner", "-loglevel", "error", "-nostdin"])
        .stdout(Stdio::null());
    c
}
type Mixer = Arc<Mutex<Vec<audio::Track>>>;
struct Session {
    child: Child,
    tracks: Mixer,
    stop: Arc<AtomicBool>,
    worker: thread::JoinHandle<()>,
}
fn launch(
    exe: &str,
    dir: &Path,
    inputs: &str,
    filter: &str,
    fps: i32,
    rate: i32,
    cpu: bool,
    test: bool,
    output: &str,
) -> Result<Session> {
    let mut cmd = ff(exe, dir);
    cmd.args(
        "-probesize 32 -analyzeduration 0 -f f32le -ar 48000 -ac 2 -i pipe:0".split_whitespace(),
    );
    for arg in inputs.lines() {
        cmd.arg(arg);
    }
    cmd.args([
        "-filter_complex",
        &format!("{filter}[v]"),
        "-map",
        "[v]",
        "-map",
        "0:a",
    ]);
    let codec = if cpu {
        "-c:v libx264 -preset ultrafast -tune zerolatency -threads 4 -pix_fmt yuv420p"
    } else {
        "-c:v h264_nvenc -preset p2 -tune ll -rc cbr"
    };
    cmd.args(codec.split_whitespace()).args(format!("-b:v {rate}M -bufsize {rate}M -bf 0 -g {fps} -r {fps} -fps_mode cfr -c:a aac -ac 2 -ar 48000 -b:a 160k -shortest").split_whitespace());
    if output.is_empty() {
        cmd.args("-f segment -segment_time 1 -segment_format mpegts %08d.ts".split_whitespace());
    } else {
        cmd.args([
            "-movflags",
            "+frag_keyframe+empty_moov+default_base_moof",
            "-f",
            "mp4",
            output,
        ]);
    }
    let mut child = cmd
        .stdin(Stdio::piped())
        .stderr(File::create(dir.join("error.log"))?)
        .spawn()?;
    let mut stream = child.stdin.take().ok_or_else(|| err("FFmpeg stdin"))?;
    let tracks: Mixer = Arc::default();
    let mix = tracks.clone();
    let stop = Arc::new(AtomicBool::new(false));
    let flag = stop.clone();
    let worker = thread::spawn(move || {
        let mut next = Instant::now() + Duration::from_millis(60);
        while !flag.load(Ordering::Acquire) {
            thread::sleep(next.saturating_duration_since(Instant::now()));
            next += Duration::from_millis(20);
            let mut samples = [0f32; 1920];
            if test {
                for (i, pair) in samples.chunks_exact_mut(2).enumerate() {
                    pair.fill(0.25 * (i as f32 * std::f32::consts::TAU / 96.).sin());
                }
            } else {
                for t in mix.lock().unwrap().iter_mut() {
                    t.mix(&mut samples)
                }
            }
            let mut block = [0u8; 7680];
            for (s, b) in samples.iter().zip(block.chunks_exact_mut(4)) {
                b.copy_from_slice(&s.clamp(-1., 1.).to_le_bytes());
            }
            if stream.write_all(&block).is_err() {
                break;
            }
        }
    });
    Ok(Session {
        child,
        worker,
        stop,
        tracks,
    })
}
impl Session {
    fn finish(self, finish: bool) -> i32 {
        let mut session = self;
        session.stop.store(true, Ordering::Release);
        let start = Instant::now();
        while finish
            && start.elapsed() < Duration::from_secs(5)
            && matches!(session.child.try_wait(), Ok(None))
        {
            thread::sleep(Duration::from_millis(20));
        }
        if matches!(session.child.try_wait(), Ok(None)) {
            let _ = session.child.kill();
        }
        let code = session
            .child
            .wait()
            .ok()
            .and_then(|s| s.code())
            .unwrap_or(-1);
        let _ = session.worker.join();
        code
    }
}
