using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Jisei
{
    /// <summary>Prism (prism.dll, beside Jisei.dll), which speaks through the running screen reader or, without one,
    /// the Windows voice. Main thread only.</summary>
    internal static class Prism
    {
        private const ulong RunningNow = 1UL << 0, SpeaksAndBrailles = 1UL << 5;

        // PrismConfig is larger than a register, so C returns it through a buffer the caller passes first.
        // Taking that buffer directly spares us its layout.
        private const int ConfigRoom = 256;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr PtrFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VoidFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong FeaturesFn(IntPtr backend);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong IdFn(IntPtr context, byte[] name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr CreateFn(IntPtr context, ulong id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int StopFn(IntPtr backend);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SayFn(IntPtr backend, byte[] text, [MarshalAs(UnmanagedType.I1)] bool interrupt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr ErrorFn(int error);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr library, string name);
        private const uint SearchItsOwnFolder = 8;

        private static PtrFn _createBest, _name;
        private static VoidFn _shutdown, _free;
        private static FeaturesFn _features;
        private static IdFn _id;
        private static CreateFn _create;
        private static StopFn _stop;
        private static SayFn _speak, _output;
        private static ErrorFn _error;
        private static IntPtr _context, _backend;
        private static bool _brailles;
        private static string _lost;   // the screen reader that stopped answering, until it is back

        /// <summary>What speaks now: "NVDA", or the name of the Windows voice.</summary>
        public static string Speaker { get; private set; }

        /// <summary>Null when it can speak, or what is wrong.</summary>
        public static string Open(string folder)
        {
            var path = Path.Combine(folder, "prism.dll");
            var library = LoadLibraryExW(path, IntPtr.Zero, SearchItsOwnFolder);
            if (library == IntPtr.Zero) return path + " did not load, Windows error " + Marshal.GetLastWin32Error();
            PtrFn configInit, init;
            try
            {
                configInit = Bind<PtrFn>(library, "prism_config_init");
                init = Bind<PtrFn>(library, "prism_init");
                _shutdown = Bind<VoidFn>(library, "prism_shutdown");
                _createBest = Bind<PtrFn>(library, "prism_registry_create_best");
                _id = Bind<IdFn>(library, "prism_registry_id");
                _create = Bind<CreateFn>(library, "prism_registry_create");
                _free = Bind<VoidFn>(library, "prism_backend_free");
                _name = Bind<PtrFn>(library, "prism_backend_name");
                _features = Bind<FeaturesFn>(library, "prism_backend_get_features");
                _speak = Bind<SayFn>(library, "prism_backend_speak");
                _output = Bind<SayFn>(library, "prism_backend_output");
                _stop = Bind<StopFn>(library, "prism_backend_stop");
                _error = Bind<ErrorFn>(library, "prism_error_string");
            }
            catch (EntryPointNotFoundException e) { return "prism.dll lacks " + e.Message; }

            var config = Marshal.AllocHGlobal(ConfigRoom);
            try { _context = init(configInit(config)); }
            finally { Marshal.FreeHGlobal(config); }
            if (_context == IntPtr.Zero) return "Prism did not start";
            return Use(_createBest(_context)) ? null : "Prism found no screen reader and no Windows voice";
        }

        /// <summary>Null when the line went out, or what is wrong. A screen reader that has closed gives way to
        /// whatever else can speak, and gets its place back once it is running again.</summary>
        public static string Say(string text, bool interrupt)
        {
            if (_context == IntPtr.Zero) return "Prism is not running";
            if (_lost != null) TryToReturn();
            var line = Utf8(text);
            var error = _backend == IntPtr.Zero ? -1 : Send(line, interrupt);
            if (error == 0) return null;
            var failed = Speaker;
            if (!Use(_createBest(_context))) return "nothing can speak";
            if (_lost == null && failed != Speaker) _lost = failed;
            error = Send(line, interrupt);
            return error == 0 ? null : Speaker + " refused a line: " + Text(_error(error));
        }

        public static void Stop()
        {
            if (_backend != IntPtr.Zero) _stop(_backend);
        }

        public static void Close()
        {
            Use(IntPtr.Zero);
            if (_context != IntPtr.Zero) _shutdown(_context);
            _context = IntPtr.Zero;
        }

        private static int Send(byte[] line, bool interrupt) =>
            _brailles ? _output(_backend, line, interrupt) : _speak(_backend, line, interrupt);

        private static void TryToReturn()
        {
            var again = _create(_context, _id(_context, Utf8(_lost)));
            if (again == IntPtr.Zero) return;
            if ((_features(again) & RunningNow) == 0) { _free(again); return; }
            Stop();
            Use(again);
        }

        private static bool Use(IntPtr backend)
        {
            if (_backend != IntPtr.Zero) _free(_backend);
            _backend = backend;
            if (backend == IntPtr.Zero) return false;
            Speaker = Text(_name(backend));
            _brailles = (_features(backend) & SpeaksAndBrailles) != 0;
            if (Speaker == _lost) _lost = null;
            Plugin.Log.LogInfo("[speech] through " + Speaker);
            return true;
        }

        private static T Bind<T>(IntPtr library, string name) where T : Delegate
        {
            var address = GetProcAddress(library, name);
            if (address == IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

        private static string Text(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            var length = 0;
            while (Marshal.ReadByte(p, length) != 0) length++;
            var bytes = new byte[length];
            Marshal.Copy(p, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
