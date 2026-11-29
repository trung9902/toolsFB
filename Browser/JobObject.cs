using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace LushCare.Browser
{
    /// <summary>
    /// Windows Job Object wrapper providing kernel-level process containment.
    /// Configured with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE so that when the JobObject handle
    /// is closed (session teardown, timeout, or unexpected host termination/crash),
    /// the entire Chrome + ChromeDriver + Renderers + GPU process tree is terminated by the kernel.
    /// </summary>
    public class JobObject : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int JobObjectInfoClass, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateJobObject(IntPtr hJob, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetProcessId(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(
            IntPtr hProcess,
            out FILETIME lpCreationTime,
            out FILETIME lpExitTime,
            out FILETIME lpKernelTime,
            out FILETIME lpUserTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(
            IntPtr hProcess,
            uint dwFlags,
            StringBuilder lpExeName,
            ref uint lpdwSize);

        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        private const uint PROCESS_TERMINATE = 0x0001;
        private const uint PROCESS_SET_QUOTA = 0x0100;
        private const uint WAIT_OBJECT_0 = 0x00000000;
        private const uint WAIT_TIMEOUT = 0x00000102;

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryLimit;
            public UIntPtr PeakJobMemoryLimit;
        }

        private IntPtr _handle;
        private bool _disposed;
        private static readonly object _staticLock = new object();
        private static JobObject _defaultJob;

        public static JobObject Default
        {
            get
            {
                if (_defaultJob == null)
                {
                    lock (_staticLock)
                    {
                        if (_defaultJob == null)
                        {
                            _defaultJob = new JobObject();
                        }
                    }
                }
                return _defaultJob;
            }
        }

        public static void Initialize()
        {
            var _ = Default;
        }

        public static bool AssignProcessToJob(Process process)
        {
            return Default.AssignProcess(process);
        }

        public static bool AssignProcessToJob(int processId)
        {
            return Default.AssignProcess(processId);
        }

        public static bool AssignProcessToJob(IntPtr hProcess)
        {
            if (Default._handle == IntPtr.Zero || hProcess == IntPtr.Zero) return false;
            try
            {
                return AssignProcessToJobObject(Default._handle, hProcess);
            }
            catch
            {
                return false;
            }
        }

        public IntPtr Handle => _handle;
        public bool IsValid => _handle != IntPtr.Zero;

        public JobObject(string name = null)
        {
            _handle = CreateJobObject(IntPtr.Zero, name);
            if (_handle == IntPtr.Zero)
            {
                return;
            }

            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

            int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
            IntPtr extendedInfoPtr = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(info, extendedInfoPtr, false);
                SetInformationJobObject(_handle, JobObjectExtendedLimitInformation, extendedInfoPtr, (uint)length);
            }
            finally
            {
                Marshal.FreeHGlobal(extendedInfoPtr);
            }
        }

        public bool AssignProcess(Process process)
        {
            if (_handle == IntPtr.Zero || process == null) return false;
            try
            {
                if (process.HasExited) return false;
                return AssignProcessToJobObject(_handle, process.Handle);
            }
            catch
            {
                return false;
            }
        }

        public bool AssignProcess(int processId)
        {
            if (_handle == IntPtr.Zero || processId <= 0) return false;
            try
            {
                using (var p = Process.GetProcessById(processId))
                {
                    if (AssignProcess(p)) return true;
                }
            }
            catch { }

            // Direct Win32 handle fallback with required job permissions
            try
            {
                IntPtr hProcess = OpenProcess(PROCESS_SET_QUOTA | PROCESS_TERMINATE, false, processId);
                if (hProcess != IntPtr.Zero)
                {
                    try
                    {
                        return AssignProcessToJobObject(_handle, hProcess);
                    }
                    finally
                    {
                        CloseHandle(hProcess);
                    }
                }
            }
            catch { }

            return false;
        }

        public void TerminateProcesses(uint exitCode = 0)
        {
            if (_handle != IntPtr.Zero)
            {
                try
                {
                    TerminateJobObject(_handle, exitCode);
                }
                catch { }
            }
        }

        /// <summary>
        /// Chờ có giới hạn (bounded wait) cho một tiến trình thoát tự nhiên.
        /// </summary>
        public static bool WaitForProcessExitBounded(Process process, int timeoutMs = 2000)
        {
            if (process == null) return true;
            try
            {
                if (process.HasExited) return true;
                return process.WaitForExit(timeoutMs);
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Xác minh trực tiếp trên chính handle của đối tượng Process (không mở lại theo PID)
        /// rằng tiến trình đang sống và đầy đủ định danh thuộc về phiên làm việc này.
        /// Bắt buộc từ chối khi thiếu hoặc sai bất kỳ định danh nào.
        /// </summary>
        private static bool TryVerifyOwnedProcessHandle(
            Process process,
            int recordedPid,
            DateTime? recordedStartTime,
            string expectedNameKeyword,
            out IntPtr verifiedHandle)
        {
            verifiedHandle = IntPtr.Zero;

            if (process == null ||
                recordedPid <= 0 ||
                !recordedStartTime.HasValue ||
                string.IsNullOrWhiteSpace(expectedNameKeyword))
            {
                return false;
            }

            try
            {
                if (process.HasExited)
                {
                    return false;
                }

                if (process.Id != recordedPid)
                {
                    return false;
                }

                IntPtr hProcess = process.Handle;
                if (hProcess == IntPtr.Zero)
                {
                    return false;
                }

                // 1. Xác minh PID và trạng thái còn sống trực tiếp trên chính kernel handle đó
                uint handlePid = GetProcessId(hProcess);
                if (handlePid == 0 || handlePid != (uint)recordedPid)
                {
                    return false;
                }

                if (WaitForSingleObject(hProcess, 0) != WAIT_TIMEOUT)
                {
                    return false;
                }

                // 2. Xác minh StartTime trực tiếp trên chính handle (chống PID recycling)
                if (!GetProcessTimes(hProcess, out FILETIME creationTime, out _, out _, out _))
                {
                    return false;
                }

                long creationFileTime = (((long)creationTime.dwHighDateTime) << 32) | (uint)creationTime.dwLowDateTime;
                DateTime actualStartUtc = DateTime.FromFileTimeUtc(creationFileTime);
                DateTime expectedStartUtc = recordedStartTime.Value.Kind == DateTimeKind.Utc
                    ? recordedStartTime.Value
                    : recordedStartTime.Value.ToUniversalTime();

                if (Math.Abs((actualStartUtc - expectedStartUtc).TotalSeconds) > 1.0)
                {
                    return false;
                }

                // 3. Xác minh tên tiến trình trực tiếp trên chính handle (tránh mở lại theo PID)
                uint capacity = 1024;
                var exePathBuilder = new StringBuilder((int)capacity);
                if (!QueryFullProcessImageName(hProcess, 0, exePathBuilder, ref capacity) || capacity == 0)
                {
                    return false;
                }

                string imageName = Path.GetFileNameWithoutExtension(exePathBuilder.ToString());
                if (string.IsNullOrEmpty(imageName) ||
                    imageName.IndexOf(expectedNameKeyword.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }

                verifiedHandle = hProcess;
                return true;
            }
            catch
            {
                verifiedHandle = IntPtr.Zero;
                return false;
            }
        }

        /// <summary>
        /// Xác minh tiến trình có còn sống và thực sự thuộc về phiên làm việc này hay không.
        /// Bắt buộc đầy đủ process != null, recordedPid &gt; 0, recordedStartTime != null, expectedNameKeyword != null/rỗng.
        /// </summary>
        public static bool IsSessionProcessStillAliveAndOwned(Process process, int recordedPid, DateTime? recordedStartTime, string expectedNameKeyword = null)
        {
            return TryVerifyOwnedProcessHandle(process, recordedPid, recordedStartTime, expectedNameKeyword, out _);
        }

        /// <summary>
        /// Xác minh đầy đủ định danh thuộc phiên trên chính handle của đối tượng Process và
        /// kết thúc trực tiếp qua CÙNG handle đó bằng TerminateProcess (không mở lại hay taskkill theo PID).
        /// </summary>
        public static bool VerifyAndTerminateOwnedProcess(
            Process process,
            int recordedPid,
            DateTime? recordedStartTime,
            string expectedNameKeyword,
            uint exitCode = 1,
            int waitExitMs = 1500)
        {
            if (!TryVerifyOwnedProcessHandle(process, recordedPid, recordedStartTime, expectedNameKeyword, out IntPtr verifiedHandle))
            {
                return false;
            }

            try
            {
                bool terminated = TerminateProcess(verifiedHandle, exitCode);
                if (!terminated)
                {
                    return WaitForSingleObject(verifiedHandle, 0) == WAIT_OBJECT_0;
                }

                if (waitExitMs > 0)
                {
                    WaitForSingleObject(verifiedHandle, (uint)waitExitMs);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (_handle != IntPtr.Zero)
                {
                    try
                    {
                        TerminateJobObject(_handle, 0);
                    }
                    catch { }
                    CloseHandle(_handle);
                    _handle = IntPtr.Zero;
                }
            }
        }

        ~JobObject()
        {
            Dispose(false);
        }
    }
}