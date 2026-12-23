use super::*;
use std::fs;
fn segment(name: &str) -> bool {
    name.len() == 11 && name.ends_with(".ts") && name.as_bytes()[..8].iter().all(u8::is_ascii_digit)
}
pub fn scan(
    dir: &Path,
    seconds: usize,
    previous: usize,
    consumed: &str,
) -> Result<(usize, Vec<String>)> {
    if seconds == 0 {
        return Err(err("Длительность не выбрана"));
    }
    let mut files = Vec::new();
    for entry in fs::read_dir(dir)? {
        let name = entry?.file_name().to_string_lossy().into_owned();
        if segment(&name) {
            files.push(name)
        }
    }
    files.sort_unstable();
    files.pop(); // The newest segment is still being written.
    let old = files.partition_point(|v| v.as_str() <= consumed);
    let total = previous + files.len() - old;
    let drop = if total >= seconds * 2 {
        total - seconds
    } else {
        0
    };
    if drop > 0 {
        for name in files.drain(..old + drop.saturating_sub(previous)) {
            fs::remove_file(dir.join(name))?;
        }
    } else {
        files.drain(..old);
    }
    Ok((previous.saturating_sub(drop), files))
}
struct Scratch(std::path::PathBuf);
impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}
pub fn save(exe: &str, dir: &Path, names: &str, dest: &Path) -> Result<()> {
    let path = dir.join("save");
    fs::create_dir(&path)?;
    let scratch = Scratch(path);
    let temp = &scratch.0;
    let mut list = String::new();
    for name in names.lines() {
        if !segment(name) {
            return Err(err("Недопустимый фрагмент"));
        }
        let from = dir.join(name);
        let to = temp.join(name);
        if fs::hard_link(&from, &to).is_err() {
            fs::copy(from, to)?;
        }
        list.push_str(&format!("file {name}\n"));
    }
    fs::write(temp.join("list.txt"), list)?;
    let output = ff(exe, temp)
        .args(
            "-f concat -i list.txt -map 0:v -map 0:a -c copy -bsf:a aac_adtstoasc clip.mp4"
                .split_whitespace(),
        )
        .output()?;
    if !output.status.success() {
        return Err(err(&String::from_utf8_lossy(&output.stderr)));
    }
    let clip = temp.join("clip.mp4");
    if fs::hard_link(&clip, dest).is_ok() {
        return Ok(());
    }
    let part = dest.with_extension("mp4.part");
    let mut file = File::create_new(&part)?;
    let result = io::copy(&mut File::open(clip)?, &mut file).and_then(|_| file.sync_all());
    drop(file);
    if let Err(e) = result {
        let _ = fs::remove_file(part);
        return Err(e);
    }
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    extern "system" {
        fn MoveFileW(a: *const u16, b: *const u16) -> i32;
    }
    let w = |p: &Path| p.as_os_str().encode_wide().chain([0]).collect::<Vec<_>>();
    if unsafe { MoveFileW(w(&part).as_ptr(), w(dest).as_ptr()) } == 0 {
        let e = io::Error::last_os_error();
        let _ = fs::remove_file(part);
        return Err(e);
    }
    Ok(())
}
#[test]
fn cycles() {
    for seconds in [60, 120, 300, 1200] {
        let dir = std::env::temp_dir().join(format!("lr-check-{}-{seconds}", std::process::id()));
        fs::create_dir(&dir).unwrap();
        let _guard = Scratch(dir.clone());
        for n in 0..=seconds * 3 {
            fs::write(dir.join(format!("{n:08}.ts")), []).unwrap();
            if n == seconds * 2 - 1 {
                assert_eq!(scan(&dir, seconds, 0, "").unwrap().1.len(), n)
            }
            if n == seconds * 2 || n == seconds * 3 {
                let files = scan(&dir, seconds, 0, "").unwrap().1;
                assert_eq!(files.len(), seconds);
                assert_eq!(files[0], format!("{:08}.ts", n - seconds));
            }
        }
        assert_eq!(scan(&dir, seconds, seconds, "").unwrap().0, 0);
        assert!(dir.join(format!("{:08}.ts", seconds * 3)).exists());
    }
}
