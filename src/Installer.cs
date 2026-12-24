using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace GmZh
{
    internal enum Mode { Ready, Installed, Running, Missing, Blocked, Partial }

    internal class Status
    {
        public Mode Mode;
        public string Title, Detail, Version;
    }

    internal static class Installer
    {
        const string Supported = "3.12.0";
        static readonly string[] Names = { "launchpad_zh_cn.qm", "player_zh_cn.qm" };
        static readonly string[] English = { "launchpad_en.qm", "player_en.qm" };
        static readonly string[] Reference = {
            "383E9515961A90FC07730F19FA63E881460C1B8FCFA995F67AE44C4915DF11CB",
            "C019AB7607044F691966DDD38FF82926C730E9699925732851240D8F1A624855"
        };
        static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
        internal static string RecordsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GenymotionZH");

        static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 4 || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/') || path.IndexOf(':', 2) >= 0 ||
                path.IndexOfAny(new [] { '\0', '*', '?', '"', '<', '>', '|' }) >= 0)
                throw new InvalidOperationException("请选择本地磁盘上的完整安装目录。");
            string full = Path.GetFullPath(path).TrimEnd('\\');
            if (full.Length < 4 || new DriveInfo(full.Substring(0, 3)).DriveType != DriveType.Fixed)
                throw new InvalidOperationException("请选择本地固定磁盘上的安装目录。");
            return full;
        }

        static IEnumerable<KeyValuePair<string, string>> Registered()
        {
            var result = new List<KeyValuePair<string, string>>();
            foreach (RegistryHive hive in new [] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (RegistryView view in new [] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (RegistryKey top = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninst = top.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (uninst == null) continue;
                    foreach (string key in uninst.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey entry = uninst.OpenSubKey(key))
                            {
                                if (entry == null) continue;
                                string name = entry.GetValue("DisplayName") as string;
                                if (name == null || !name.StartsWith("Genymotion", StringComparison.OrdinalIgnoreCase)) continue;
                                string path = entry.GetValue("InstallLocation") as string;
                                if (string.IsNullOrWhiteSpace(path)) continue;
                                string version = entry.GetValue("DisplayVersion") as string;
                                result.Add(new KeyValuePair<string, string>(Normalize(path.Trim('"')), (version ?? "").Trim()));
                            }
                        }
                        catch (UnauthorizedAccessException) { }
                        catch (IOException) { }
                        catch (InvalidOperationException) { }
                        catch (ArgumentException) { }
                    }
                }
            }
            return result;
        }

        internal static string[] Discover()
        {
            var roots = new HashSet<string>(Paths);
            try
            {
                foreach (var entry in Registered()) roots.Add(entry.Key);
            }
            catch (Exception) { /* Manual selection remains available if registry access fails. */ }
            foreach (var dir in new [] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string programs = Environment.GetFolderPath(dir);
                if (programs.Length > 0) roots.Add(Path.Combine(programs, "Genymobile", "Genymotion"));
            }
            foreach (DriveInfo drive in DriveInfo.GetDrives())
                if (drive.DriveType == DriveType.Fixed) roots.Add(Path.Combine(drive.Name, "Genymotion"));
            return roots.Where(r => File.Exists(Path.Combine(r, "genymotion.exe")) &&
                File.Exists(Path.Combine(r, "player.exe")) && Directory.Exists(Path.Combine(r, "translations")))
                .OrderBy(r => r, Paths).ToArray();
        }

        static bool Running(string root)
        {
            foreach (string process in new [] { "genymotion", "player" })
            {
                Process[] list = Process.GetProcessesByName(process);
                try
                {
                    foreach (Process p in list)
                    {
                        try
                        {
                            string path = p.MainModule.FileName;
                            if (Paths.Equals(root, Path.GetDirectoryName(path))) return true;
                        }
                        catch (InvalidOperationException) { /* process has exited */ }
                        catch (Win32Exception) { return true; } // Cannot rule out an elevated instance.
                    }
                }
                finally { foreach (Process p in list) p.Dispose(); }
            }
            return false;
        }

        static string Hash(Stream stream)
        {
            stream.Position = 0;
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        static byte[] Package(int index)
        {
            using (Stream data = Assembly.GetExecutingAssembly().GetManifestResourceStream(Names[index]))
            using (MemoryStream copy = new MemoryStream())
            {
                if (data == null || data.Length < 16) throw new InvalidOperationException("助手内的语言包缺失，请重新获取完整程序。");
                data.CopyTo(copy);
                return copy.ToArray();
            }
        }

        static Status Result(Mode state, string title, string detail, string version = "")
        {
            return new Status { Mode = state, Title = title, Detail = detail, Version = version };
        }

        static string Explain(Exception e)
        {
            if (e is InvalidOperationException) return e.Message;
            if (e is PathTooLongException) return "目录路径过长，请选择较短的安装路径。";
            if (e is UnauthorizedAccessException) return "没有访问权限，请检查安装目录和本地应用数据目录的权限。";
            if (e is ArgumentException || e is NotSupportedException) return "目录路径无效，请重新选择。";
            return "无法完成文件检查或操作，请检查权限和文件占用情况。" + e.Message;
        }

        internal static Status Inspect(string root)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(root))
                    using (var session = new Session()) return session.Check(root);
            }
            catch (DirectoryNotFoundException) { }
            catch (Exception e) { return Result(Mode.Blocked, "暂时无法操作", Explain(e)); }
            return Result(Mode.Missing, "请选择安装目录", "请选择包含 genymotion.exe、player.exe 和 translations 的目录。");
        }

        internal static void Install(string root) { Install(root, null); }
        internal static void Install(string root, Action<int> progress) { Change(root, false, progress); }
        internal static void Restore(string root) { Change(root, true, null); }

        static void Change(string root, bool restore, Action<int> progress)
        {
            try
            {
                using (var mutex = new Mutex(false, @"Local\GenymotionZH-FileOperation"))
                {
                    bool acquired;
                    try { acquired = mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) throw new InvalidOperationException("另一个助手正在操作，请稍后重试。");
                    try
                    {
                        using (var session = new Session())
                        {
                            Status state = session.Check(root);
                            if (restore && (state.Mode == Mode.Installed || state.Mode == Mode.Partial))
                                session.Remove();
                            else if (!restore && state.Mode == Mode.Ready)
                                session.Add(progress);
                            else throw new InvalidOperationException(state.Title + "。" + state.Detail);
                        }
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            catch (DirectoryNotFoundException e) { throw new InvalidOperationException("找不到安装目录，请重新选择。", e); }
            catch (Exception e) { throw new InvalidOperationException(Explain(e), e); }
        }

        // Keep open handles to each directory component throughout the operation.
        sealed class Session : IDisposable
        {
            readonly List<SafeFileHandle> directories = new List<SafeFileHandle>();
            readonly string[] ids = new string[2], digests = new string[2];
            string root, folder, profile, key, record, token;
            bool complete;

            public void Dispose()
            {
                foreach (var h in directories) h.Dispose();
            }

            void Hold(string dir)
            {
                string current = Path.GetPathRoot(dir);
                foreach (string part in dir.Substring(current.Length).Split('\\'))
                {
                    current = Path.Combine(current, part);
                    directories.Add(Native.DirectoryHandle(current, 0));
                }
            }

            string Final(int i) { return Path.Combine(folder, Names[i]); }
            string Staged(int i) { return Path.Combine(folder, ".gmzh-" + token + "-" + i + ".tmp"); }

            string Mismatch()
            {
                for (int i = 0; i < 2; ++i)
                    using (FileStream f = Native.Open(Path.Combine(folder, English[i]), false))
                        if (f == null || Hash(f) != Reference[i]) return English[i];
                return null;
            }

            internal Status Check(string input)
            {
                root = Normalize(input);
                Hold(root);
                folder = Path.Combine(root, "translations");
                directories.Add(Native.DirectoryHandle(folder, 0));
                foreach (string exe in new [] { "genymotion.exe", "player.exe" })
                    using (FileStream f = Native.Open(Path.Combine(root, exe), false))
                        if (f == null) throw new DirectoryNotFoundException();

                string[] versions = Registered().Where(x => Paths.Equals(x.Key, root) && x.Value.Length != 0)
                    .Select(x => x.Value).Distinct().ToArray();
                string version = string.Join(" / ", versions);
                if (Running(root))
                    return Result(Mode.Running, "请先退出 Genymotion 和正在运行的模拟器", "退出后点击「重新检测」，助手不会结束进程。", version);

                profile = Normalize(RecordsDirectory);
                Hold(Path.GetDirectoryName(profile));
                bool hasProfile = Directory.Exists(profile);
                if (hasProfile) directories.Add(Native.DirectoryHandle(profile, 0));
                else if (File.Exists(profile)) throw new InvalidOperationException("本地安装记录目录被同名文件占用。");
                key = Hash(new MemoryStream(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
                record = Path.Combine(profile, key + ".txn");
                for (int i = 0; i < 2; ++i) digests[i] = Hash(new MemoryStream(Package(i)));
                if (hasProfile)
                {
                    using (var log = Native.Open(record, false))
                    {
                        if (log != null)
                        {
                            ReadRecord(log);
                            return Existing(version);
                        }
                    }
                }
                for (int i = 0; i < 2; ++i)
                    using (var file = Native.Open(Final(i), false))
                        if (file != null)
                            return Result(Mode.Blocked, "已有同名语言包", "请先检查并备份 " + Names[i] + "，助手不会覆盖它。", version);

                if (versions.Any(v => v != Supported))
                    return Result(Mode.Blocked, "版本不匹配", "仅支持 Genymotion Desktop " + Supported + "，请选择对应版本的目录。", version);
                string mismatch = Mismatch();
                if (mismatch != null)
                    return Result(Mode.Blocked, "英文语言包不匹配", "请检查 " + mismatch + " 是否为原版 3.12.0 文件。", version);
                if (CultureInfo.CurrentUICulture.Name != "zh-CN" || CultureInfo.CurrentCulture.Name != "zh-CN")
                    return Result(Mode.Blocked, "系统语言不匹配", "此版本需要 Windows 显示语言和区域格式为简体中文（中国）。", Supported);
                directories.Add(Native.DirectoryHandle(folder, Native.AddFile));
                directories.Add(Native.DirectoryHandle(hasProfile ? profile : Path.GetDirectoryName(profile),
                    hasProfile ? Native.AddFile : Native.AddDirectory));
                return Result(Mode.Ready, "可以安装简体中文", "已核对两份英文语言包，安装后重新启动 Genymotion 即可生效。", Supported);
            }

            // The record contains only fixed names, the path hash, a random staging ID,
            // the expected digests and Windows file identities. Never interpret a recorded path.
            string RecordText()
            {
                return "GenymotionZH/1\n" + Supported + "\n" + key + "\n" + token + "\n" +
                    Names[0] + "|" + digests[0] + "|" + ids[0] + "\n" +
                    Names[1] + "|" + digests[1] + "|" + ids[1] + "\n" + (complete ? "C" : "P");
            }

            void ReadRecord(FileStream log)
            {
                var bad = new InvalidOperationException("安装记录无效，无法确认文件归属。请保留现有文件并检查本地记录。");
                if (log.Length > 1024) throw bad;
                log.Position = 0;
                string raw;
                using (var reader = new StreamReader(log, Encoding.ASCII, false, 1024, true)) raw = reader.ReadToEnd();
                string[] parts = raw.Split('\n');
                Guid guid;
                if (parts.Length != 7 || !Guid.TryParseExact(parts[3], "N", out guid)) throw bad;
                token = guid.ToString("N");
                for (int i = 0; i < 2; ++i)
                {
                    ids[i] = parts[i + 4].Split('|').Last();
                    if (ids[i].Length != 24 || !ids[i].All(Uri.IsHexDigit)) throw bad;
                }
                complete = parts[6] == "C";
                if (raw != RecordText()) throw bad;
            }

            bool Owned(FileStream file, int i)
            {
                return Native.Identity(file.SafeFileHandle) == ids[i] && Hash(file) == digests[i];
            }

            Status Existing(string version)
            {
                // A product update may remove or replace the English files. Their
                // availability determines the displayed version, never the right to undo.
                bool compatible = false;
                try { compatible = (version.Length == 0 || version == Supported) && Mismatch() == null; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (InvalidOperationException) { }
                if (compatible) version = Supported;
                bool intact = complete, modified = false;
                for (int i = 0; i < 2; ++i)
                {
                    using (var f = Native.Open(Final(i), false))
                    {
                        if (f == null) intact = false;
                        else if (!Owned(f, i)) modified = true;
                    }
                }
                if (modified) return Result(Mode.Partial, "语言包已被更改", "恢复时仅移除可核实的文件，保留已修改或替换的文件。", version);
                if (!intact) return Result(Mode.Partial, "发现未完成的操作", "请先恢复原状，清理已核实的语言包和临时文件。", version);
                return Result(Mode.Installed, "已安装简体中文", compatible ? "重新打开 Genymotion 后生效。" :
                    "当前版本或英文资源已改变，建议恢复原状以移除旧语言包。", version);
            }

            internal void Add(Action<int> progress)
            {
                if (!Directory.Exists(profile)) Directory.CreateDirectory(profile);
                directories.Add(Native.DirectoryHandle(profile, Native.AddFile));
                token = Guid.NewGuid().ToString("N");
                var staged = new FileStream[2];
                FileStream log = null;
                try
                {
                    for (int i = 0; i < 2; ++i)
                    {
                        var f = staged[i] = Native.New(Staged(i));
                        // NTFS can report zero links while delete-pending.
                        ids[i] = Native.Identity(f.SafeFileHandle);
                        Native.Disposition(f, true);
                        byte[] data = Package(i);
                        f.Write(data, 0, data.Length);
                        f.Flush(true);
                        if (Hash(f) != digests[i]) throw new InvalidOperationException("语言包写入校验失败。");
                    }
                    log = Native.New(record);
                    Native.Disposition(log, true);
                    byte[] text = Encoding.ASCII.GetBytes(RecordText());
                    log.Write(text, 0, text.Length);
                    log.Flush(true);
                    ReadRecord(log);
                    Native.Disposition(log, false);
                    for (int i = 0; i < 2; ++i)
                    {
                        if (Running(root)) throw new InvalidOperationException("Genymotion 或模拟器正在运行，请退出后重试。");
                        Native.Disposition(staged[i], false);
                        Native.Publish(staged[i], Final(i));
                        if (!Owned(staged[i], i)) throw new InvalidOperationException("安装后的语言包校验失败。");
                        if (progress != null) progress(i + 1);
                    }
                    log.Position = log.Length - 1;
                    log.WriteByte((byte)'C');
                    log.Flush(true);
                }
                catch
                {
                    // Roll back via the original, still-exclusive handles, never by pathname.
                    bool cleaned = true;
                    foreach (var f in staged)
                        if (f != null)
                        {
                            try { Native.Disposition(f, true); }
                            catch (IOException) { cleaned = false; }
                        }
                    if (cleaned && log != null) Native.Disposition(log, true);
                    if (!cleaned) throw new InvalidOperationException("安装中断，请重新检测并选择「恢复原状」。");
                    throw;
                }
                finally
                {
                    foreach (var f in staged) if (f != null) f.Dispose();
                    if (log != null) log.Dispose();
                }
            }

            internal void Remove()
            {
                var skipped = new List<string>();
                using (var log = Native.Open(record, true))
                {
                    if (log == null) throw new InvalidOperationException("找不到安装记录，请重新检测。");
                    ReadRecord(log);
                    if (Running(root)) throw new InvalidOperationException("请退出 Genymotion 和模拟器后重试。");
                    for (int i = 0; i < 2; ++i)
                    {
                        foreach (string path in new [] { Final(i), Staged(i) })
                        {
                            // A foreign file might be readable but not share delete access.
                            using (var probe = Native.Open(path, false))
                            {
                                if (probe == null) continue;
                                if (!Owned(probe, i))
                                {
                                    skipped.Add(Path.GetFileName(path));
                                    continue;
                                }
                            }
                            // Check identity and content again on the actual deletion handle.
                            using (var f = Native.Open(path, true))
                            {
                                if (f == null) continue;
                                if (Owned(f, i)) Native.Disposition(f, true);
                                else skipped.Add(Path.GetFileName(path));
                            }
                        }
                    }
                    Native.Disposition(log, true);
                }
                if (skipped.Count != 0)
                    throw new InvalidOperationException("已清理可核实的文件。下列文件已被更改，已保留：" + string.Join("、", skipped));
            }
        }

        // Open the final component itself, never a link target. Reject reparse points
        // and multiple hard links. File identities, verification and deletion use one handle.
        static class Native
        {
            internal const uint AddFile = 2, AddDirectory = 4;
            const uint Read = 0x80000000, Write = 0x40000000, Delete = 0x10000;
            const uint CreateNew = 1, OpenExisting = 3, OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
            [StructLayout(LayoutKind.Sequential)]
            struct FileInfo
            {
                public uint Attributes;
                public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
                public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern SafeFileHandle CreateFile(string name, uint access, FileShare share,
                IntPtr security, uint mode, uint flags, IntPtr template);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool GetFileInformationByHandle(SafeFileHandle h, out FileInfo info);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, byte[] data, uint size);

            static Exception Error(int code)
            {
                if (code == 5) return new UnauthorizedAccessException();
                if (code == 2 || code == 3) return new DirectoryNotFoundException();
                if (code == 80 || code == 183) return new IOException("发现同名文件，已停止操作。");
                if (code == 32 || code == 33) return new IOException("文件正被占用，请关闭相关程序。");
                return new IOException(new Win32Exception(code).Message);
            }

            static FileInfo Info(SafeFileHandle h)
            {
                FileInfo info;
                if (!GetFileInformationByHandle(h, out info)) throw Error(Marshal.GetLastWin32Error());
                if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("检测到符号链接或重解析点，请使用原始安装目录。");
                return info;
            }

            // All callers supply normalized absolute paths on a fixed local disk.
            // A record or staging filename can exceed MAX_PATH in a deep directory.
            static string NativePath(string path)
            {
                if (path.Length < 248) return path;
                if (path.Length >= 32767-4) throw new PathTooLongException();
                if (path[1] != ':' || path[2] != '\\') throw new ArgumentException();
                return @"\\?\" + path;
            }

            internal static SafeFileHandle DirectoryHandle(string path, uint access)
            {
                SafeFileHandle h = CreateFile(NativePath(path), access, FileShare.ReadWrite, IntPtr.Zero, OpenExisting,
                    OpenReparsePoint | BackupSemantics, IntPtr.Zero);
                if (h.IsInvalid) throw Error(Marshal.GetLastWin32Error());
                try
                {
                    if ((Info(h).Attributes & (uint)FileAttributes.Directory) == 0) throw new DirectoryNotFoundException();
                    return h;
                }
                catch { h.Dispose(); throw; }
            }

            internal static string Identity(SafeFileHandle h)
            {
                var info = Info(h);
                if (info.Links != 1 || (info.IndexHigh == 0 && info.IndexLow == 0))
                    throw new InvalidOperationException("无法确认文件的唯一身份，请检查硬链接和文件系统。");
                return info.Volume.ToString("X8") + info.IndexHigh.ToString("X8") + info.IndexLow.ToString("X8");
            }

            internal static FileStream Open(string path, bool delete)
            {
                var h = CreateFile(NativePath(path), Read | (delete ? Delete : 0), FileShare.Read,
                    IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
                if (h.IsInvalid)
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == 2) return null;
                    throw Error(code);
                }
                try
                {
                    Identity(h);
                    return new FileStream(h, FileAccess.Read);
                }
                catch { h.Dispose(); throw; }
            }

            internal static FileStream New(string path)
            {
                var h = CreateFile(NativePath(path), Read | Write | Delete, FileShare.None, IntPtr.Zero, CreateNew, OpenReparsePoint, IntPtr.Zero);
                if (h.IsInvalid) throw Error(Marshal.GetLastWin32Error());
                return new FileStream(h, FileAccess.ReadWrite);
            }

            internal static void Disposition(FileStream f, bool remove)
            {
                // FILE_DISPOSITION_INFO.DeleteFile (BOOLEAN).
                if (!SetFileInformationByHandle(f.SafeFileHandle, 4, new [] { remove ? (byte)1 : (byte)0 }, 1))
                    throw Error(Marshal.GetLastWin32Error());
            }

            internal static void Publish(FileStream f, string path)
            {
                // FILE_RENAME_INFO: ReplaceIfExists = FALSE, RootDirectory = NULL.
                int lengthOffset = IntPtr.Size * 2, nameOffset = lengthOffset + 4;
                byte[] name = Encoding.Unicode.GetBytes(NativePath(path));
                byte[] info = new byte[nameOffset + name.Length + 2];
                BitConverter.GetBytes(name.Length).CopyTo(info, lengthOffset);
                name.CopyTo(info, nameOffset);
                if (!SetFileInformationByHandle(f.SafeFileHandle, 3, info, (uint)info.Length))
                    throw Error(Marshal.GetLastWin32Error());
            }
        }
    }
}
