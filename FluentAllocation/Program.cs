using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace FluentAllocation
{
    // the entry point, in place of the generated one:
    // keeps the app to one instance
    //
    // a project file opened from Explorer while the app runs becomes a tab of the window there;
    // a second window would restore the same tabs and save the same files
    public static partial class Program
    {
        private const string InstanceKey = "main"; // the key the first instance registers under

        // starts the app, unless a running instance takes this start over
        [STAThread]
        private static void Main()
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            if (RedirectedToRunningInstance()) return;

            Application.Start(start =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            });
        }

        // true where a running instance took this start over:
        // - the first instance: takes the key and hears every later start
        // - a later instance: hands its activation over to the first one, brings the window there to the front and ends
        private static bool RedirectedToRunningInstance()
        {
            AppActivationArguments args = AppInstance.GetCurrent().GetActivatedEventArgs();
            AppInstance first = AppInstance.FindOrRegisterForKey(InstanceKey);
            if (first.IsCurrent)
            {
                first.Activated += (_, activated) => App.OpenActivation(activated);
                return false;
            }

            // the hand over waits on another thread, so this STA thread keeps pumping while it does
            IntPtr done = CreateEvent(IntPtr.Zero, true, false, null);
            Task.Run(() =>
            {
                first.RedirectActivationToAsync(args).AsTask().Wait();
                SetEvent(done);
            });
            _ = CoWaitForMultipleObjects(0, uint.MaxValue, 1, [done], out _);
            CloseHandle(done);

            // this process was just started by the user, so it may bring the window that takes over to the front
            try
            {
                using Process running = Process.GetProcessById((int)first.ProcessId);
                SetForegroundWindow(running.MainWindowHandle);
            }
            catch (ArgumentException)
            {
                // the first instance ended in the meantime
            }
            return true;
        }


        // === win32 api imports ===

        // https://learn.microsoft.com/en-us/windows/win32/api/synchapi/nf-synchapi-createeventw
        [LibraryImport("kernel32.dll", EntryPoint = "CreateEventW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial IntPtr CreateEvent(IntPtr attributes, [MarshalAs(UnmanagedType.Bool)] bool manualReset, [MarshalAs(UnmanagedType.Bool)] bool initialState, string? name);

        // https://learn.microsoft.com/en-us/windows/win32/api/synchapi/nf-synchapi-setevent
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetEvent(IntPtr handle);

        // https://learn.microsoft.com/en-us/windows/win32/api/handleapi/nf-handleapi-closehandle
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseHandle(IntPtr handle);

        // https://learn.microsoft.com/en-us/windows/win32/api/combaseapi/nf-combaseapi-cowaitformultipleobjects
        [LibraryImport("ole32.dll")]
        private static partial uint CoWaitForMultipleObjects(uint flags, uint timeout, uint count, [In] IntPtr[] handles, out uint index);

        // https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetForegroundWindow(IntPtr window);
    }
}
