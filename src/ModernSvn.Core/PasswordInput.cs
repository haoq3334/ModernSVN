using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ModernSvn.Core
{
    // Framework Process creates a BOM-writing StreamWriter before callers can use its BaseStream.
    // Native pipes keep password transport independent of the host's console encoding.
    internal sealed class PasswordInput : IDisposable
    {
        internal Process Process;
        internal Stream Input;
        internal StreamReader Output, Error;
        [StructLayout(LayoutKind.Sequential)] struct Security { internal int Length; internal IntPtr Descriptor; internal int Inherit; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup
        {
            internal int Size; internal string Reserved, Desktop, Title;
            internal int X, Y, Width, Height, CountX, CountY, Fill, Flags;
            internal short Show, ReservedSize; internal IntPtr ReservedPointer, Stdin, Stdout, Stderr;
        }
        [StructLayout(LayoutKind.Sequential)] struct Info { internal IntPtr Process, Thread; internal int Pid, Tid; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref Security security, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(SafeFileHandle handle, int mask, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, int flags, IntPtr environment, string directory, ref Startup startup, out Info info);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint SearchPath(string path, string file, string extension, int size, StringBuilder result, IntPtr part);
        static void Check(bool value) { if (!value) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
        internal static PasswordInput Start(string executable, string arguments)
        {
            var path = new StringBuilder(32768);
            uint length = SearchPath(null, executable, ".exe", path.Capacity, path, IntPtr.Zero);
            if (length == 0 || length >= path.Capacity) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var security = new Security { Length = Marshal.SizeOf(typeof(Security)), Inherit = 1 };
            SafeFileHandle inputRead = null, inputWrite = null, outputRead = null, outputWrite = null, errorRead = null, errorWrite = null;
            var result = new PasswordInput(); Info info = new Info();
            try
            {
                Check(CreatePipe(out inputRead, out inputWrite, ref security, 16384));
                Check(CreatePipe(out outputRead, out outputWrite, ref security, 0));
                Check(CreatePipe(out errorRead, out errorWrite, ref security, 0));
                Check(SetHandleInformation(inputWrite, 1, 0)); Check(SetHandleInformation(outputRead, 1, 0)); Check(SetHandleInformation(errorRead, 1, 0));
                var startup = new Startup { Size = Marshal.SizeOf(typeof(Startup)), Flags = 0x100,
                    Stdin = inputRead.DangerousGetHandle(), Stdout = outputWrite.DangerousGetHandle(), Stderr = errorWrite.DangerousGetHandle() };
                Check(CreateProcess(path.ToString(), new StringBuilder(SvnClient.QuoteArgument(path.ToString()) + " " + arguments), IntPtr.Zero, IntPtr.Zero, true,
                    0x08000004, IntPtr.Zero, null, ref startup, out info)); // hidden and suspended until managed handle acquired
                result.Process = Process.GetProcessById(info.Pid);
                var handle = result.Process.Handle;
                result.Input = new FileStream(inputWrite, FileAccess.Write); inputWrite = null;
                result.Output = new StreamReader(new FileStream(outputRead, FileAccess.Read), Encoding.UTF8); outputRead = null;
                result.Error = new StreamReader(new FileStream(errorRead, FileAccess.Read), Encoding.UTF8); errorRead = null;
                if (ResumeThread(info.Thread) == uint.MaxValue) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                return result;
            }
            catch
            {
                if (result.Process != null) { try { result.Process.Kill(); } catch (InvalidOperationException) { } }
                result.Dispose(); throw;
            }
            finally
            {
                inputRead?.Dispose(); inputWrite?.Dispose(); outputRead?.Dispose(); outputWrite?.Dispose(); errorRead?.Dispose(); errorWrite?.Dispose();
                if (info.Thread != IntPtr.Zero) CloseHandle(info.Thread); if (info.Process != IntPtr.Zero) CloseHandle(info.Process);
            }
        }
        public void Dispose() { Input?.Dispose(); Output?.Dispose(); Error?.Dispose(); Process?.Dispose(); }
    }
}
