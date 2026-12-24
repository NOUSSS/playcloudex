use sha2::{Digest,Sha256};use std::{fs,io::Write,time::Instant};use rayon::prelude::*;
fn sha(o:&[u8])->String{Sha256::digest(o).iter().map(|b|format!("{b:02x}")).collect()}
fn gz(o:&[u8])->Vec<u8>{let mut e=flate2::write::GzEncoder::new(Vec::with_capacity(o.len()),flate2::Compression::fast());e.write_all(o).unwrap();e.finish().unwrap()}
fn main(){let a:Vec<String>=std::env::args().collect();if a.len()<2{return}
 let l:Vec<_>=fs::read_dir(&a[1]).unwrap().map(|e|e.unwrap().path()).collect();let mo=l.iter().map(|p|fs::metadata(p).unwrap().len()).sum::<u64>()as f64/1048576.;
 let u=fs::read(&l[0]).unwrap();let m=u.len()as f64/1048576.;let t=Instant::now();for _ in 0..8{std::hint::black_box(sha(&u));}println!("Rust sha256 : {:.0} Mo/s",8.*m/t.elapsed().as_secs_f64());
 let t=Instant::now();let mut n=0;for _ in 0..8{n=gz(&u).len()}println!("Rust gzip rapide : {:.0} Mo/s ({n} octets)",8.*m/t.elapsed().as_secs_f64());
 let c=(std::thread::available_parallelism().unwrap().get()/2).clamp(1,8);let pool=rayon::ThreadPoolBuilder::new().num_threads(c).build().unwrap();
 for _ in 0..3{let _=fs::remove_dir_all(&a[2]);fs::create_dir(&a[2]).unwrap();let t=Instant::now();pool.install(||l.par_iter().for_each(|p|{let o=fs::read(p).unwrap();let h=sha(&o);fs::write(format!("{}/{h}.gz",a[2]),gz(&o)).unwrap()}));println!("Rust preparation de {mo:.0} Mo ({c} a la fois) : {:.0} ms",t.elapsed().as_secs_f64()*1e3)}
}
