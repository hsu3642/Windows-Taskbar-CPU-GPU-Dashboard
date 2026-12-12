using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace TaskbarTemps {
    // A user-initiated, version-pinned download. Never run a downloaded installer.
    internal static class SensorSetup {
        internal const string Url="https://www.alcpu.com/CoreTemp/CoreTemp64.zip";
        const string ZipHash="407A5DFFBCAF43098200B7F6AE7875974CB7F1891B535837055DE09A1F3D154F";
        internal static string LocalZip {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CoreTemp64.zip");}}
        internal static void Prepare(){
            if(File.Exists(LocalZip)){
                using(var file=File.OpenRead(LocalZip))Extract(file);
                return;
            }
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(Url);
            req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=15000;
            using(var response=(HttpWebResponse)req.GetResponse())
            using(var input=response.GetResponseStream())
            using(var buffer=new MemoryStream()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("官方下载地址已变更。");
                byte[] block=new byte[32768];
                int n;
                while((n=input.Read(block,0,block.Length))>0){
                    if(buffer.Length+n>2097152)throw new IOException("下载文件超出预期大小。");
                    buffer.Write(block,0,n);
                }
                buffer.Position=0;
                Extract(buffer);
            }
        }
        static void Extract(Stream stream){
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=ZipHash)
                    throw new InvalidDataException("文件与已验证的 Core Temp 1.21 x64 不符。可自行从官网获取并运行 Core Temp。");
            }
            stream.Position=0;
            string dest=Path.GetDirectoryName(ReaderHost.SensorPath);
            if(Directory.Exists(dest) || File.Exists(dest))
                throw new IOException("已保留现有 CoreTemp 目录。请先自行启动已有的 Core Temp，或将该目录移走。");
            string temp=dest+"."+Guid.NewGuid().ToString("N");
            string[] names={"Core Temp.exe","License.txt","Readme.txt","Changes.txt","Core Temp Gadget & Addons.url"};
            Directory.CreateDirectory(temp);
            try{
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                    foreach(var name in names)zip.GetEntry(name).ExtractToFile(Path.Combine(temp,name));
                }
                if(!ReaderHost.Matches(Path.Combine(temp,"Core Temp.exe")))throw new InvalidDataException("传感器组件校验失败。");
                File.WriteAllText(Path.Combine(temp,"CoreTemp.ini"),
                    "[Display]\r\nMinimized=1;\r\nHideTaskbarButton=1;\r\nFahr=0;\r\n"+
                    "[General]\r\nAutoUpdateCheck=0;\r\nEnLog=0;\r\nPlugins=0;\r\nReadInt=1000;\r\nSingleInstance=1;\r\n"+
                    "[System tray]\r\nSystrayOption=-1;\r\n[Windows 7 Taskbar button settings]\r\nW7TBEnable=0;\r\n");
                Directory.Move(temp,dest);
            }finally{
                if(Directory.Exists(temp)){
                    foreach(var name in names)File.Delete(Path.Combine(temp,name));
                    File.Delete(Path.Combine(temp,"CoreTemp.ini"));
                    Directory.Delete(temp);
                }
            }
        }
    }
}
