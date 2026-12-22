const fs=require("node:fs"), crypto=require("node:crypto");
const version=process.argv[2];
if(!/^\d+\.\d+\.\d+$/.test(version)) throw Error("Invalid release version");
const name="LightReplay-Setup.exe", data=fs.readFileSync(name);
if(data.toString("ascii",0,2)!=="MZ"||data.length<1000000) throw Error("Invalid installer");
const hash=b=>crypto.createHash("sha256").update(b).digest("hex");
const sha256=hash(data);
fs.writeFileSync("update.json", JSON.stringify({version,sha256,bytes:data.length},null,2)+"\n");
fs.writeFileSync("SHA256SUMS.txt",[name,"update.json"].map(file=>hash(fs.readFileSync(file))+"  "+file+"\n").join(""));
