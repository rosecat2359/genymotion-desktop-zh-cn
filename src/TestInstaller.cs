// All writes, including the operation log, go under a fresh folder beside this test executable.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace GmZh
{
    internal static class TestInstaller
    {
        const string A = "launchpad_zh_cn.qm", B = "player_zh_cn.qm";
        static string source, scratch;
        static int assertions;

        static void Assert(bool ok, string why)
        {
            if (!ok) throw new Exception(why);
            assertions++;
        }

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException e)
            {
                Assert(e.Message.Any(c => c >= '\u4e00' && c <= '\u9fff'), "Expected a Chinese diagnostic");
                return;
            }
            throw new Exception("Unsafe action succeeded");
        }

        static void State(string root, Mode want)
        {
            Status got = Installer.Inspect(root);
            Assert(got.Mode == want, root + " expected " + want + ", got " + got.Mode + " " + got.Title + " " + got.Detail);
        }

        static string FileAt(string root, string name) { return Path.Combine(root, "translations", name); }

        static string CheckedChild(string parent, string child)
        {
            string path = Path.GetFullPath(child);
            if (!path.StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ||
                path.Equals(Path.GetFullPath(parent), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Outside isolated test folder: " + path);
            return path;
        }

        static string Fixture(string name)
        {
            string root = Path.Combine(scratch, name);
            Directory.CreateDirectory(Path.Combine(root, "translations"));
            File.WriteAllText(Path.Combine(root, "genymotion.exe"), "");
            File.WriteAllText(Path.Combine(root, "player.exe"), "");
            foreach (string file in new [] { "launchpad_en.qm", "player_en.qm" })
                File.Copy(FileAt(source, file), FileAt(root, file));
            File.WriteAllText(FileAt(root, "keep.me"), "unrelated");
            return root;
        }

        static void Pristine(string root)
        {
            Assert(!File.Exists(FileAt(root, A)) && !File.Exists(FileAt(root, B)), "Left a Chinese package");
            Assert(Directory.GetFileSystemEntries(Path.Combine(root, "translations")).Length == 3, "Unexpected files");
            Assert(File.ReadAllText(FileAt(root, "keep.me")) == "unrelated", "Modified unrelated file");
            foreach (string file in new [] { "launchpad_en.qm", "player_en.qm" })
                Assert(File.ReadAllBytes(FileAt(source, file)).SequenceEqual(File.ReadAllBytes(FileAt(root, file))), "Modified English");
        }

        static void InstallAndRestore()
        {
            string root = Fixture("安装 目录");
            State(root, Mode.Ready);
            Assert(!Directory.Exists(Installer.RecordsDirectory), "Inspection wrote to local profile");
            Assert(Installer.Inspect(root).Version == "3.12.0", "Wrong validated version");
            Installer.Install(root + "\\");
            State(root, Mode.Installed);
            foreach (string file in new [] { A, B })
            using (Stream expected = Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
            using (MemoryStream copy = new MemoryStream())
            {
                expected.CopyTo(copy);
                Assert(copy.ToArray().SequenceEqual(File.ReadAllBytes(FileAt(root, file))), "Wrong package " + file);
            }
            Reject(() => Installer.Install(root));
            string other = Fixture("independent");
            State(other, Mode.Ready);
            Installer.Install(other);
            Installer.Restore(root.ToUpperInvariant());
            State(other, Mode.Installed);
            Installer.Restore(other);
            Reject(() => Installer.Restore(root));
            State(root, Mode.Ready);
            Pristine(root);
            Pristine(other);
        }

        static void ConflictAndRollback()
        {
            string root = Fixture("conflict");
            string existing = FileAt(root, B);
            File.WriteAllText(existing, "original");
            State(root, Mode.Blocked);
            Reject(() => Installer.Install(root));
            Reject(() => Installer.Restore(root));
            Assert(File.ReadAllText(existing) == "original" && !File.Exists(FileAt(root, A)), "Overwrote existing file");
            File.Delete(existing);
            bool afterFirst = false;
            Reject(() => Installer.Install(root, count =>
            {
                if (count == 1)
                {
                    afterFirst = File.Exists(FileAt(root, A));
                    File.WriteAllText(existing, "original");
                }
            }));
            Assert(afterFirst && File.ReadAllText(existing) == "original", "Race lost the external file");
            Assert(!File.Exists(FileAt(root, A)), "First file did not roll back");
            File.Delete(existing);
            State(root, Mode.Ready);
            Pristine(root);
        }

        static void UpgradesAndEdits()
        {
            string root = Fixture("upgrade");
            Installer.Install(root);
            File.WriteAllText(FileAt(root, "player_en.qm"), "new version");
            State(root, Mode.Installed);
            Assert(Installer.Inspect(root).Version != "3.12.0", "Reported an unverified, upgraded version as 3.12.0");
            Installer.Restore(root);
            State(root, Mode.Blocked);
            Reject(() => Installer.Install(root));
            Assert(!File.Exists(FileAt(root, A)) && !File.Exists(FileAt(root, B)), "Upgrade prevented restore");
            Assert(File.ReadAllText(FileAt(root, "player_en.qm")) == "new version", "Overwrote the upgrade");

            root = Fixture("modified");
            Installer.Install(root);
            File.WriteAllText(FileAt(root, B), "user changes");
            State(root, Mode.Partial);
            Reject(() => Installer.Restore(root));
            Assert(!File.Exists(FileAt(root, A)) && File.ReadAllText(FileAt(root, B)) == "user changes", "Edited file lost");

            root = Fixture("replacement");
            Installer.Install(root);
            string original = FileAt(root, A);
            File.Move(original, original + ".backup");
            File.Copy(original + ".backup", original);
            State(root, Mode.Partial);
            Reject(() => Installer.Restore(root));
            Assert(File.Exists(original) && File.Exists(original + ".backup") && !File.Exists(FileAt(root, B)), "Deleted identical replacement");

            root = Fixture("missing");
            Installer.Install(root);
            File.Delete(FileAt(root, B));
            State(root, Mode.Partial);
            Installer.Restore(root);
            Pristine(root);
        }

        static void Interrupt()
        {
            string root = Fixture("interrupted");
            using (Process child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                "--interrupt " + Path.GetFileName(scratch)) { UseShellExecute = false, CreateNoWindow = true }))
            {
                Assert(child.WaitForExit(15000) && child.ExitCode == 37, "Interrupt fixture failed");
            }
            Assert(File.Exists(FileAt(root, A)) && !File.Exists(FileAt(root, B)), "Not interrupted halfway");
            State(root, Mode.Partial);
            Installer.Restore(root);
            Pristine(root);
        }

        static void Checks()
        {
            State(null, Mode.Missing);
            State(scratch, Mode.Missing);
            Reject(() => Installer.Install(".."));
            Reject(() => Installer.Install(@"\\invalid\share"));
            Reject(() => Installer.Install(@"D:relative"));
            Reject(() => Installer.Install(new string('x', 1000)));
            string root = Fixture("locale");
            CultureInfo original = Thread.CurrentThread.CurrentUICulture;
            try
            {
                Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
                State(root, Mode.Blocked);
                Reject(() => Installer.Install(root));
            }
            finally { Thread.CurrentThread.CurrentUICulture = original; }
            Pristine(root);

            string dir = Path.Combine(root, "translations");
            DirectorySecurity old = Directory.GetAccessControl(dir), denied = Directory.GetAccessControl(dir);
            denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,
                FileSystemRights.CreateFiles, AccessControlType.Deny));
            try
            {
                Directory.SetAccessControl(dir, denied);
                State(root, Mode.Blocked);
                Reject(() => Installer.Install(root));
            }
            finally { Directory.SetAccessControl(dir, old); }
            Pristine(root);
            File.Delete(Path.Combine(root, "player.exe"));
            State(root, Mode.Missing);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateSymbolicLink(string link, string target, uint flags);

        static void LinkedDirectory()
        {
            string root = Fixture("redirected");
            string dir = Path.Combine(root, "translations"), target = Path.Combine(scratch, "external");
            Directory.Move(CheckedChild(scratch, dir), CheckedChild(scratch, target));
            if (!CreateSymbolicLink(dir, target, 3) && !CreateSymbolicLink(dir, target, 1))
            {
                Console.WriteLine("SKIP symbolic link test (Windows error {0})", Marshal.GetLastWin32Error());
                return;
            }
            try
            {
                State(root, Mode.Blocked);
                Reject(() => Installer.Install(root));
                Assert(Directory.GetFiles(target).Length == 3, "Wrote into linked directory");
            }
            finally { Directory.Delete(dir); }
        }

        static void Running()
        {
            string root = Fixture("busy"), exe = Path.Combine(root, "player.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, exe, true);
            using (Process child = Process.Start(new ProcessStartInfo(exe, "--busy")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }))
            {
                try
                {
                    Assert(child.StandardOutput.ReadLine() == "ready", "Busy fixture failed");
                    State(root, Mode.Running);
                    Reject(() => Installer.Install(root));
                    Pristine(root);
                }
                finally { child.StandardInput.Close(); child.WaitForExit(5000); }
            }
            State(root, Mode.Ready);
        }

        static void InvalidRecord()
        {
            string root = Fixture("record");
            Installer.Install(root);
            string record = Directory.GetFiles(Installer.RecordsDirectory).Single();
            File.WriteAllText(record, "..\\outside");
            State(root, Mode.Blocked);
            Reject(() => Installer.Restore(root));
            Assert(File.Exists(FileAt(root, A)) && File.Exists(FileAt(root, B)), "Removed with invalid record");
        }

        static void LostOrSwapped()
        {
            string first = Fixture("first"), second = Fixture("second");
            Installer.Install(first);
            string a = Directory.GetFiles(Installer.RecordsDirectory).Single();
            byte[] record = File.ReadAllBytes(a);
            File.Delete(a);
            State(first, Mode.Blocked);
            Reject(() => Installer.Restore(first));
            Reject(() => Installer.Install(first));
            Assert(File.Exists(FileAt(first, A)) && File.Exists(FileAt(first, B)), "Removed unrecorded packages");
            Installer.Install(second);
            string b = Directory.GetFiles(Installer.RecordsDirectory).Single();
            File.Copy(b, a);
            State(first, Mode.Blocked);
            Reject(() => Installer.Restore(first));
            Assert(File.Exists(FileAt(first, A)) && File.Exists(FileAt(first, B)), "Used a different installation's record");
            File.WriteAllBytes(a, record);
            Installer.Restore(first);
            Installer.Restore(second);
            Pristine(first);
            Pristine(second);
        }

        static void BusyDuringRemoval()
        {
            string root = Fixture("locked-edit");
            Installer.Install(root);
            File.WriteAllText(FileAt(root, A), "external edit");
            using (var edited = File.Open(FileAt(root, A), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Reject(() => Installer.Restore(root));
                Assert(File.ReadAllText(FileAt(root, A)) == "external edit", "Modified a locked foreign file");
                Assert(!File.Exists(FileAt(root, B)), "Locked foreign file blocked cleanup of owned package");
            }
            Assert(Directory.GetFiles(Installer.RecordsDirectory).Length == 0, "Kept an obsolete record");

            root = Fixture("locked");
            Installer.Install(root);
            using (var locked = File.Open(FileAt(root, B), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Reject(() => Installer.Restore(root));
                Assert(File.Exists(FileAt(root, B)), "Removed locked target");
            }
            Assert(Directory.GetFiles(Installer.RecordsDirectory).Length == 1, "Cannot retry interrupted removal");
            Installer.Restore(root);
            Pristine(root);
        }

        static int Main(string[] args)
        {
            try
            {
                if (args[0] == "--busy") { Console.WriteLine("ready"); Console.ReadLine(); return 0; }
                bool interrupt = args[0] == "--interrupt";
                if (!interrupt)
                {
                    source = Path.GetFullPath(args[0]);
                    Console.WriteLine("Read-only discovery: {0}", string.Join(", ", Installer.Discover()));
                    Status status = Installer.Inspect(source);
                    Console.WriteLine("Read-only source check: {0}, {1} {2}", status.Version, status.Mode, status.Detail);
                }
                string name = interrupt ? args[1] : Guid.NewGuid().ToString("N").Substring(0,16);
                if(name.Length != 16 || !name.All(Uri.IsHexDigit)) throw new ArgumentException("Invalid session name");
                scratch = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
                Installer.RecordsDirectory = Path.Combine(scratch, "records");
                if (interrupt)
                {
                    Installer.Install(Path.Combine(scratch, "interrupted"), n => { if (n == 1) Environment.Exit(37); });
                    return 2;
                }

                Directory.CreateDirectory(scratch);
                try
                {
                    InstallAndRestore();
                    ConflictAndRollback();
                    UpgradesAndEdits();
                    Interrupt();
                    Checks();
                    LinkedDirectory();
                    Running();
                    LostOrSwapped();
                    BusyDuringRemoval();
                    InvalidRecord();
                    // Exercise a >260-character transaction filename via the Win32 layer.
                    string deepProfile = Path.Combine(scratch, new string('r', Math.Max(12,200-scratch.Length)));
                    Installer.RecordsDirectory = deepProfile;
                    string deepRoot = Fixture("nested");
                    Installer.Install(deepRoot);
                    State(deepRoot, Mode.Installed);
                    Installer.Restore(deepRoot);
                    Pristine(deepRoot);
                    Console.WriteLine("PASS Installer ({0} assertions)", assertions);
                }
                finally { Directory.Delete(CheckedChild(AppDomain.CurrentDomain.BaseDirectory, scratch), true); }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
