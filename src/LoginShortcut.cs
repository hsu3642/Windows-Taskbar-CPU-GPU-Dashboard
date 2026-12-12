using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TaskbarTemps {
    // One ordinary shortcut in the signed-in user's Startup folder. Only the
    // separate sensor process can request elevation, exactly as on manual start.
    internal sealed class LoginShortcut {
        readonly string path, target;

        internal LoginShortcut(string directory, string executable) {
            path = String.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, "任务栏温度.lnk");
            target = executable;
        }

        void AccessLink(bool create) {
            dynamic shell = null, link = null;
            try {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                link = shell.CreateShortcut(path);
                if (create) {
                    link.TargetPath = target;
                    link.WorkingDirectory = Path.GetDirectoryName(target);
                    link.Description = "登录 Windows 后显示 CPU 和 GPU 实时温度";
                    link.IconLocation = target + ",0";
                    link.Save();
                } else if (!String.Equals((string)link.TargetPath, target, StringComparison.OrdinalIgnoreCase)
                           || !String.IsNullOrEmpty((string)link.Arguments)) {
                    throw new IOException("启动文件夹中已有其他同名快捷方式，已保留原文件。");
                }
            } finally {
                if (link != null) Marshal.ReleaseComObject((object)link);
                if (shell != null) Marshal.ReleaseComObject((object)shell);
            }
        }

        internal bool Enabled {
            get {
                if (path == null || !Directory.Exists(Path.GetDirectoryName(path)))
                    throw new DirectoryNotFoundException("无法访问当前账户的启动文件夹。");
                if (!File.Exists(path)) return false;
                AccessLink(false);
                return true;
            }
        }

        internal void SetEnabled(bool enable) {
            if (Enabled == enable) return;
            if (enable) AccessLink(true);
            else File.Delete(path);
            if (Enabled != enable) throw new IOException("未能保存开机自启动设置。");
        }

        internal MenuItem CreateItem() {
            var item = new MenuItem("开机自启动");
            try { item.Checked = Enabled; }
            catch (Exception ex) {
                item.Text += "（无法读取）";
                item.Click += delegate {
                    MessageBox.Show(ex.Message, "任务栏温度", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                return item;
            }
            item.Click += delegate {
                try {
                    SetEnabled(!item.Checked);
                    item.Checked = !item.Checked;
                } catch (Exception ex) {
                    MessageBox.Show("无法更改开机自启动设置。\r\n" + ex.Message,
                                    "任务栏温度", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            return item;
        }
    }
}
