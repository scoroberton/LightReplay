use std::{fs,env};
#[link(name="kernel32")]
extern "system"{
fn BeginUpdateResourceW(p:*const u16,delete:i32)->isize;
fn UpdateResourceW(h:isize,kind:usize,id:usize,lang:u16,p:*const u8,n:u32)->i32;
fn EndUpdateResourceW(h:isize,discard:i32)->i32;
}
fn main(){
let file:Vec<u16>=env::args().nth(1).unwrap().encode_utf16().chain([0]).collect();
let ico=fs::read("LightReplay.ico").unwrap();
let mut group=ico[..6].to_vec();
unsafe{
let h=BeginUpdateResourceW(file.as_ptr(),0);assert_ne!(h,0);
for i in 0..u16::from_le_bytes([ico[4],ico[5]]) as usize{
 let b=&ico[6+i*16..];let pos=u32::from_le_bytes(b[12..16].try_into().unwrap()) as usize;
 let n=u32::from_le_bytes(b[8..12].try_into().unwrap());
 group.extend_from_slice(&b[..12]);group.extend_from_slice(&((i+1) as u16).to_le_bytes());
 assert_ne!(UpdateResourceW(h,3,i+1,0,ico[pos..pos+n as usize].as_ptr(),n),0);
}
assert_ne!(UpdateResourceW(h,14,1,0,group.as_ptr(),group.len() as u32),0);
assert_ne!(EndUpdateResourceW(h,0),0);
}}
