using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Media;
using Windows.Media.Control;

namespace HeadsetVoiceBridge
{
    public class AppProfile
    {
        public string name = "Antigravity";
        public string process = "Antigravity";
        public bool enabled = true;
        public string start_hotkey = "ctrl+m";
        public string stop_hotkey = "";
        public string send_key = "enter";
    }

    public class AppConfig
    {
        public string trigger = "prev_track";
        public int trigger_vk = 0;
        public string send_trigger = "next_track";
        public int send_trigger_vk = 0;
        public bool auto_send_on_stop = false;
        public int send_settle_ms = 600;
        public int double_press_ms = 900;
        public bool switch_mic = false;
        public string talk_mic = "";
        public string restore_mic = "";
        public int mic_settle_ms = 500;
        public bool beep_feedback = false;
        public bool smtc_takeover = true;
        public bool yield_when_other_playing = true;
        public bool show_tray_icon = true;
        public List<AppProfile> profiles = new List<AppProfile>();

        public static AppConfig CreateDefault()
        {
            var c = new AppConfig();
            c.profiles.Add(new AppProfile
            {
                name = "Antigravity",
                process = "Antigravity",
                enabled = true,
                start_hotkey = "ctrl+m",
                stop_hotkey = "",
                send_key = "enter"
            });
            return c;
        }
    }

    [ComImport, Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    internal interface ISystemMediaTransportControlsInterop
    {
        void GetForWindow([In] IntPtr appWindow, [In] ref Guid riid, [MarshalAs(UnmanagedType.IInspectable)] out object result);
    }

    internal static class AudioHelper
    {
        private const int eCapture = 1;
        private const int DEVICE_STATE_ACTIVE = 1;
        private const int STGM_READ = 0;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            int GetCount(out uint pcDevices);
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, out IntPtr ppInterface);
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out int cProps);
            int GetAt(int iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptrVal;
        }

        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
        private class PolicyConfigClientCom { }

        [Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr fmt);
            int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr fmt);
            int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
            int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr fmt, IntPtr mix);
            int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr p1, IntPtr p2);
            int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr p1);
            int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, ref PROPERTYKEY key, IntPtr val);
            int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, ref PROPERTYKEY key, IntPtr val);
            int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
        }

        private static string ReadFriendlyName(IMMDevice dev)
        {
            IPropertyStore ps;
            if (dev.OpenPropertyStore(STGM_READ, out ps) != 0 || ps == null) return "";
            PROPERTYKEY key = new PROPERTYKEY
            {
                fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
                pid = 14
            };
            PROPVARIANT pv;
            if (ps.GetValue(ref key, out pv) != 0 || pv.ptrVal == IntPtr.Zero) return "";
            return Marshal.PtrToStringUni(pv.ptrVal) ?? "";
        }

        public static List<KeyValuePair<string, string>> ListActiveCaptureDevices()
        {
            var list = new List<KeyValuePair<string, string>>();
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
            IMMDeviceCollection col;
            if (en.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return list;
            uint count;
            col.GetCount(out count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice dev;
                if (col.Item(i, out dev) == 0 && dev != null)
                {
                    string id;
                    dev.GetId(out id);
                    list.Add(new KeyValuePair<string, string>(id ?? "", ReadFriendlyName(dev)));
                }
            }
            return list;
        }

        public static KeyValuePair<string, string> GetDefaultCapture()
        {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(eCapture, 1, out dev) != 0 || dev == null)
                return new KeyValuePair<string, string>("", "");
            string id;
            dev.GetId(out id);
            return new KeyValuePair<string, string>(id ?? "", ReadFriendlyName(dev));
        }

        public static string FindCaptureId(string match)
        {
            if (string.IsNullOrEmpty(match)) return "";
            var list = ListActiveCaptureDevices();
            foreach (var item in list)
            {
                if (string.Equals(item.Value, match, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.Key, match, StringComparison.OrdinalIgnoreCase))
                    return item.Key;
            }
            foreach (var item in list)
            {
                if (item.Value.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0)
                    return item.Key;
            }
            return "";
        }

        public static bool SetDefaultCapture(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return false;
            var policy = (IPolicyConfig)(new PolicyConfigClientCom());
            int hr0 = policy.SetDefaultEndpoint(deviceId, 0);
            int hr1 = policy.SetDefaultEndpoint(deviceId, 1);
            int hr2 = policy.SetDefaultEndpoint(deviceId, 2);
            return hr0 == 0 && hr1 == 0 && hr2 == 0;
        }
    }

    internal static class Win32
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int SW_RESTORE = 9;
        public const byte VK_SHIFT = 0x10;
        public const byte VK_CONTROL = 0x11;
        public const byte VK_MENU = 0x12;
        public const byte VK_LWIN = 0x5B;
        public const byte VK_RETURN = 0x0D;
        public const byte VK_SPACE = 0x20;
        public const byte VK_TAB = 0x09;
        public const byte VK_ESCAPE = 0x1B;
        public const int VK_MEDIA_NEXT_TRACK = 0xB0;
        public const int VK_MEDIA_PREV_TRACK = 0xB1;
        public const int VK_MEDIA_STOP = 0xB2;
        public const int VK_MEDIA_PLAY_PAUSE = 0xB3;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        public static string GetProcessName(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0) return "";
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                    return p.ProcessName ?? "";
            }
            catch { return ""; }
        }

        public static List<string> ListWindowProcesses()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                int len = GetWindowTextLength(hWnd);
                if (len <= 0) return true;
                string pn = GetProcessName(hWnd);
                if (!string.IsNullOrEmpty(pn) && !seen.Contains(pn))
                {
                    seen.Add(pn);
                    list.Add(pn);
                }
                return true;
            }, IntPtr.Zero);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static IntPtr FindProcessWindow(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return IntPtr.Zero;
            var pids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName(procName))
                pids.Add((uint)p.Id);
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd) || GetWindowTextLength(hWnd) == 0) return true;
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pids.Contains(pid))
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static void ForceForeground(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
            IntPtr fg = GetForegroundWindow();
            uint fgPid;
            uint fgThread = GetWindowThreadProcessId(fg, out fgPid);
            uint curThread = GetCurrentThreadId();
            if (fgThread != 0 && fgThread != curThread)
            {
                AttachThreadInput(curThread, fgThread, true);
                SetForegroundWindow(hWnd);
                AttachThreadInput(curThread, fgThread, false);
            }
            else
            {
                SetForegroundWindow(hWnd);
            }
        }

        public static void SendHotkey(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return;
            string s = spec.Trim().ToLowerInvariant();
            if (s == "none" || s == "off") return;

            var mods = new List<byte>();
            byte mainKey = 0;
            foreach (var raw in s.Split('+'))
            {
                string part = raw.Trim();
                if (part == "ctrl" || part == "control") mods.Add(VK_CONTROL);
                else if (part == "alt") mods.Add(VK_MENU);
                else if (part == "shift") mods.Add(VK_SHIFT);
                else if (part == "win" || part == "meta" || part == "super") mods.Add(VK_LWIN);
                else if (part == "enter" || part == "return") mainKey = VK_RETURN;
                else if (part == "space") mainKey = VK_SPACE;
                else if (part == "tab") mainKey = VK_TAB;
                else if (part == "esc" || part == "escape") mainKey = VK_ESCAPE;
                else if (part.Length == 1 && ((part[0] >= 'a' && part[0] <= 'z') || (part[0] >= '0' && part[0] <= '9')))
                    mainKey = (byte)char.ToUpperInvariant(part[0]);
                else if (part.StartsWith("f") && part.Length <= 3)
                {
                    int fn;
                    if (int.TryParse(part.Substring(1), out fn) && fn >= 1 && fn <= 24)
                        mainKey = (byte)(0x6F + fn);
                }
            }
            if (mainKey == 0) return;

            foreach (var m in mods) keybd_event(m, 0, 0, UIntPtr.Zero);
            Thread.Sleep(25);
            keybd_event(mainKey, 0, 0, UIntPtr.Zero);
            Thread.Sleep(25);
            keybd_event(mainKey, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            for (int i = mods.Count - 1; i >= 0; i--)
                keybd_event(mods[i], 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static string TriggerDisplay(string trig, int vk)
        {
            if (vk > 0) return string.Format("自定义按键 (0x{0:X2})", vk);
            if (trig == "prev_track") return "向后滑 / 上一首 (0xB1)";
            if (trig == "next_track") return "向前滑 / 下一首 (0xB0)";
            if (trig == "play_pause") return "双击 / 播放暂停 (0xB3)";
            if (trig == "double_play_pause") return "连续两次双击（防误触）";
            if (trig == "stop") return "停止键 (0xB2)";
            return "未绑定 / 关闭";
        }

        public static int TriggerToVk(string trig, int customVk)
        {
            if (customVk > 0) return customVk;
            if (trig == "prev_track") return VK_MEDIA_PREV_TRACK;
            if (trig == "next_track") return VK_MEDIA_NEXT_TRACK;
            if (trig == "play_pause" || trig == "double_play_pause") return VK_MEDIA_PLAY_PAUSE;
            if (trig == "stop") return VK_MEDIA_STOP;
            return 0;
        }

        public static string VkToTriggerName(int vk)
        {
            if (vk == VK_MEDIA_PREV_TRACK) return "prev_track";
            if (vk == VK_MEDIA_NEXT_TRACK) return "next_track";
            if (vk == VK_MEDIA_PLAY_PAUSE) return "play_pause";
            if (vk == VK_MEDIA_STOP) return "stop";
            return "custom";
        }
    }

    internal class SettingsForm : Form
    {
        private readonly BridgeContext ctx;
        private readonly AppConfig working;
        private readonly ComboBox trigCombo;
        private readonly ComboBox sendCombo;
        private readonly Button trigRecBtn;
        private readonly Button sendRecBtn;
        private readonly CheckBox autoSendChk;
        private readonly CheckBox smtcChk;
        private readonly CheckBox yieldChk;
        private readonly CheckBox beepChk;
        private readonly CheckBox switchMicChk;
        private readonly ComboBox talkMicCombo;
        private readonly ComboBox restoreMicCombo;
        private readonly NumericUpDown micSettleNum;
        private readonly NumericUpDown sendSettleNum;
        private readonly ListBox profileList;
        private readonly TextBox pNameBox;
        private readonly ComboBox pProcCombo;
        private readonly TextBox pStartBox;
        private readonly TextBox pStopBox;
        private readonly TextBox pSendBox;

        private string recordingTarget = "";
        private readonly List<string> trigKeys = new List<string> { "prev_track", "next_track", "double_play_pause", "play_pause", "stop", "none" };
        private readonly List<string> trigLabels = new List<string>
        {
            "向后滑 / 上一首 (0xB1)",
            "向前滑 / 下一首 (0xB0)",
            "连续两次双击（防误触）",
            "双击 / 播放暂停 (0xB3)",
            "停止键 (0xB2)",
            "关闭"
        };

        public SettingsForm(BridgeContext context, AppConfig current)
        {
            ctx = context;
            var js = new JavaScriptSerializer();
            working = js.Deserialize<AppConfig>(js.Serialize(current));
            if (working.profiles == null) working.profiles = new List<AppProfile>();

            Text = "HeadsetVoiceBridge 设置";
            Size = new Size(640, 620);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);

            int y = 12;

            // --- Gestures Group ---
            var gBox = new GroupBox { Text = "耳机手势（标准蓝牙 AVRCP，兼容大部分耳机）", Left = 12, Top = y, Width = 600, Height = 160 };
            gBox.Controls.Add(new Label { Text = "说话 / 停止手势：", Left = 14, Top = 28, Width = 120 });
            trigCombo = new ComboBox { Left = 136, Top = 25, Width = 290, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var l in trigLabels) trigCombo.Items.Add(l);
            SelectTriggerCombo(trigCombo, working.trigger, working.trigger_vk);
            gBox.Controls.Add(trigCombo);

            trigRecBtn = new Button { Text = "录入手势", Left = 440, Top = 24, Width = 140, Height = 26 };
            trigRecBtn.Click += (s, e) => BeginRecord("trigger");
            gBox.Controls.Add(trigRecBtn);

            gBox.Controls.Add(new Label { Text = "发送手势：", Left = 14, Top = 62, Width = 120 });
            sendCombo = new ComboBox { Left = 136, Top = 59, Width = 290, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (var l in trigLabels) sendCombo.Items.Add(l);
            SelectTriggerCombo(sendCombo, working.send_trigger, working.send_trigger_vk);
            gBox.Controls.Add(sendCombo);

            sendRecBtn = new Button { Text = "录入手势", Left = 440, Top = 58, Width = 140, Height = 26 };
            sendRecBtn.Click += (s, e) => BeginRecord("send");
            gBox.Controls.Add(sendRecBtn);

            autoSendChk = new CheckBox { Text = "停止说话后自动发送", Left = 16, Top = 96, Width = 180, Checked = working.auto_send_on_stop };
            smtcChk = new CheckBox { Text = "动态接管 SMTC（防暂停视频抢占）", Left = 200, Top = 96, Width = 260, Checked = working.smtc_takeover };
            yieldChk = new CheckBox { Text = "后台正在播放时让给播放器（暂停时不让）", Left = 16, Top = 124, Width = 300, Checked = working.yield_when_other_playing };
            beepChk = new CheckBox { Text = "电脑端蜂鸣提示音", Left = 330, Top = 124, Width = 200, Checked = working.beep_feedback };
            gBox.Controls.Add(autoSendChk);
            gBox.Controls.Add(smtcChk);
            gBox.Controls.Add(yieldChk);
            gBox.Controls.Add(beepChk);
            Controls.Add(gBox);
            y += 168;

            // --- Mic Group ---
            var mBox = new GroupBox { Text = "麦克风与延迟", Left = 12, Top = y, Width = 600, Height = 128 };
            switchMicChk = new CheckBox { Text = "说话时自动切换麦克风", Left = 16, Top = 22, Width = 220, Checked = working.switch_mic };
            mBox.Controls.Add(switchMicChk);

            mBox.Controls.Add(new Label { Text = "说话时切到：", Left = 14, Top = 54, Width = 96 });
            talkMicCombo = new ComboBox { Left = 112, Top = 51, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
            mBox.Controls.Add(talkMicCombo);

            mBox.Controls.Add(new Label { Text = "切麦等待(ms)：", Left = 370, Top = 54, Width = 100 });
            micSettleNum = new NumericUpDown { Left = 472, Top = 51, Width = 108, Minimum = 0, Maximum = 3000, Increment = 50, Value = Math.Max(0, Math.Min(3000, working.mic_settle_ms)) };
            mBox.Controls.Add(micSettleNum);

            mBox.Controls.Add(new Label { Text = "说完恢复到：", Left = 14, Top = 88, Width = 96 });
            restoreMicCombo = new ComboBox { Left = 112, Top = 85, Width = 240, DropDownStyle = ComboBoxStyle.DropDownList };
            mBox.Controls.Add(restoreMicCombo);

            mBox.Controls.Add(new Label { Text = "发送等待(ms)：", Left = 370, Top = 88, Width = 100 });
            sendSettleNum = new NumericUpDown { Left = 472, Top = 85, Width = 108, Minimum = 0, Maximum = 5000, Increment = 50, Value = Math.Max(0, Math.Min(5000, working.send_settle_ms)) };
            mBox.Controls.Add(sendSettleNum);

            PopulateMics();
            Controls.Add(mBox);
            y += 136;

            // --- Profiles Group ---
            var pBox = new GroupBox { Text = "软件规则（切到哪个软件前台，就自动用哪套快捷键）", Left = 12, Top = y, Width = 600, Height = 216 };
            profileList = new ListBox { Left = 14, Top = 26, Width = 230, Height = 140 };
            profileList.SelectedIndexChanged += (s, e) => LoadSelectedProfile();
            pBox.Controls.Add(profileList);

            var addBtn = new Button { Text = "新增规则", Left = 14, Top = 174, Width = 110, Height = 28 };
            addBtn.Click += (s, e) => AddProfile();
            var delBtn = new Button { Text = "删除选中", Left = 134, Top = 174, Width = 110, Height = 28 };
            delBtn.Click += (s, e) => RemoveProfile();
            pBox.Controls.Add(addBtn);
            pBox.Controls.Add(delBtn);

            int rx = 262;
            pBox.Controls.Add(new Label { Text = "名称：", Left = rx, Top = 28, Width = 78 });
            pNameBox = new TextBox { Left = rx + 82, Top = 25, Width = 236 };
            pBox.Controls.Add(pNameBox);

            pBox.Controls.Add(new Label { Text = "目标进程：", Left = rx, Top = 60, Width = 78 });
            pProcCombo = new ComboBox { Left = rx + 82, Top = 57, Width = 178, DropDownStyle = ComboBoxStyle.DropDown };
            var refreshProcBtn = new Button { Text = "刷新", Left = rx + 266, Top = 56, Width = 52, Height = 25 };
            refreshProcBtn.Click += (s, e) => PopulateProcesses(pProcCombo.Text);
            pBox.Controls.Add(pProcCombo);
            pBox.Controls.Add(refreshProcBtn);

            pBox.Controls.Add(new Label { Text = "开始快捷键：", Left = rx, Top = 92, Width = 78 });
            pStartBox = new TextBox { Left = rx + 82, Top = 89, Width = 236 };
            pBox.Controls.Add(pStartBox);

            pBox.Controls.Add(new Label { Text = "结束快捷键：", Left = rx, Top = 124, Width = 78 });
            pStopBox = new TextBox { Left = rx + 82, Top = 121, Width = 236 };
            pBox.Controls.Add(pStopBox);

            pBox.Controls.Add(new Label { Text = "发送按键：", Left = rx, Top = 156, Width = 78 });
            pSendBox = new TextBox { Left = rx + 82, Top = 153, Width = 130 };
            var applyProfBtn = new Button { Text = "更新此条", Left = rx + 220, Top = 152, Width = 98, Height = 25 };
            applyProfBtn.Click += (s, e) => ApplyProfileEdit();
            pBox.Controls.Add(pSendBox);
            pBox.Controls.Add(applyProfBtn);

            pBox.Controls.Add(new Label
            {
                Text = "提示：结束键留空=与开始键相同（切换）。例：ctrl+m / ctrl+d / win+h / enter / none",
                Left = rx,
                Top = 186,
                Width = 326,
                ForeColor = Color.DimGray,
                Font = new Font("Microsoft YaHei UI", 7.8f)
            });

            Controls.Add(pBox);
            PopulateProcesses("");
            RefreshProfileList(0);
            y += 226;

            var saveBtn = new Button { Text = "保存并生效", Left = 392, Top = y, Width = 110, Height = 32 };
            saveBtn.Click += (s, e) => SaveAndClose();
            var cancelBtn = new Button { Text = "取消", Left = 510, Top = y, Width = 102, Height = 32 };
            cancelBtn.Click += (s, e) => Close();
            Controls.Add(saveBtn);
            Controls.Add(cancelBtn);

            FormClosed += (s, e) => ctx.CancelGestureRecord();
        }

        private void SelectTriggerCombo(ComboBox box, string key, int vk)
        {
            if (vk > 0)
            {
                string label = Win32.TriggerDisplay(key, vk);
                if (!box.Items.Contains(label)) box.Items.Add(label);
                box.SelectedItem = label;
                return;
            }
            int idx = trigKeys.IndexOf(key ?? "none");
            box.SelectedIndex = idx >= 0 ? idx : trigKeys.Count - 1;
        }

        private void PopulateMics()
        {
            talkMicCombo.Items.Clear();
            restoreMicCombo.Items.Clear();
            talkMicCombo.Items.Add("（保持当前不切换）");
            restoreMicCombo.Items.Add("（自动恢复说话前的麦克风）");
            foreach (var d in AudioHelper.ListActiveCaptureDevices())
            {
                talkMicCombo.Items.Add(d.Value);
                restoreMicCombo.Items.Add(d.Value);
            }
            SelectByMatch(talkMicCombo, working.talk_mic);
            SelectByMatch(restoreMicCombo, working.restore_mic);
        }

        private void SelectByMatch(ComboBox box, string match)
        {
            if (string.IsNullOrEmpty(match)) { box.SelectedIndex = 0; return; }
            for (int i = 1; i < box.Items.Count; i++)
            {
                string val = box.Items[i].ToString();
                if (string.Equals(val, match, StringComparison.OrdinalIgnoreCase) ||
                    val.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    box.SelectedIndex = i;
                    return;
                }
            }
            box.Items.Add(match);
            box.SelectedIndex = box.Items.Count - 1;
        }

        private void PopulateProcesses(string keep)
        {
            pProcCombo.Items.Clear();
            foreach (var pn in Win32.ListWindowProcesses())
                pProcCombo.Items.Add(pn);
            pProcCombo.Text = keep;
        }

        private void RefreshProfileList(int selectIdx)
        {
            profileList.Items.Clear();
            foreach (var p in working.profiles)
                profileList.Items.Add(string.Format("{0}  [{1}]  {2}", p.name, p.process, p.start_hotkey));
            if (profileList.Items.Count > 0)
                profileList.SelectedIndex = Math.Max(0, Math.Min(profileList.Items.Count - 1, selectIdx));
        }

        private void LoadSelectedProfile()
        {
            int idx = profileList.SelectedIndex;
            if (idx < 0 || idx >= working.profiles.Count) return;
            var p = working.profiles[idx];
            pNameBox.Text = p.name ?? "";
            pProcCombo.Text = p.process ?? "";
            pStartBox.Text = p.start_hotkey ?? "";
            pStopBox.Text = p.stop_hotkey ?? "";
            pSendBox.Text = p.send_key ?? "";
        }

        private void AddProfile()
        {
            working.profiles.Add(new AppProfile
            {
                name = "新软件规则",
                process = pProcCombo.Text.Trim(),
                enabled = true,
                start_hotkey = "ctrl+d",
                stop_hotkey = "",
                send_key = "enter"
            });
            RefreshProfileList(working.profiles.Count - 1);
        }

        private void RemoveProfile()
        {
            int idx = profileList.SelectedIndex;
            if (idx < 0 || idx >= working.profiles.Count) return;
            working.profiles.RemoveAt(idx);
            RefreshProfileList(idx);
        }

        private void ApplyProfileEdit()
        {
            int idx = profileList.SelectedIndex;
            if (idx < 0 || idx >= working.profiles.Count) return;
            var p = working.profiles[idx];
            p.name = string.IsNullOrEmpty(pNameBox.Text.Trim()) ? pProcCombo.Text.Trim() : pNameBox.Text.Trim();
            p.process = pProcCombo.Text.Trim();
            p.start_hotkey = pStartBox.Text.Trim().ToLowerInvariant();
            p.stop_hotkey = pStopBox.Text.Trim().ToLowerInvariant();
            p.send_key = pSendBox.Text.Trim().ToLowerInvariant();
            RefreshProfileList(idx);
        }

        private void BeginRecord(string target)
        {
            recordingTarget = target;
            trigRecBtn.Text = target == "trigger" ? "请操作耳机..." : "录入手势";
            sendRecBtn.Text = target == "send" ? "请操作耳机..." : "录入手势";
            ctx.StartGestureRecord(vk =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    string name = Win32.VkToTriggerName(vk);
                    int customVk = name == "custom" ? vk : 0;
                    if (recordingTarget == "trigger")
                    {
                        working.trigger = name;
                        working.trigger_vk = customVk;
                        SelectTriggerCombo(trigCombo, name, customVk);
                    }
                    else if (recordingTarget == "send")
                    {
                        working.send_trigger = name;
                        working.send_trigger_vk = customVk;
                        SelectTriggerCombo(sendCombo, name, customVk);
                    }
                    recordingTarget = "";
                    trigRecBtn.Text = "录入手势";
                    sendRecBtn.Text = "录入手势";
                }));
            });
        }

        private void ReadTriggerCombo(ComboBox box, out string key, out int vk)
        {
            int idx = box.SelectedIndex;
            if (idx >= 0 && idx < trigKeys.Count)
            {
                key = trigKeys[idx];
                vk = 0;
                return;
            }
            string txt = box.Text ?? "";
            int pos = txt.IndexOf("0x");
            if (pos >= 0 && pos + 4 <= txt.Length)
            {
                int parsed;
                if (int.TryParse(txt.Substring(pos + 2, 2), System.Globalization.NumberStyles.HexNumber, null, out parsed))
                {
                    key = Win32.VkToTriggerName(parsed);
                    vk = key == "custom" ? parsed : 0;
                    return;
                }
            }
            key = "none";
            vk = 0;
        }

        private void SaveAndClose()
        {
            ApplyProfileEdit();
            string tk, sk;
            int tvk, svk;
            ReadTriggerCombo(trigCombo, out tk, out tvk);
            ReadTriggerCombo(sendCombo, out sk, out svk);
            working.trigger = tk;
            working.trigger_vk = tvk;
            working.send_trigger = sk;
            working.send_trigger_vk = svk;
            working.auto_send_on_stop = autoSendChk.Checked;
            working.smtc_takeover = smtcChk.Checked;
            working.yield_when_other_playing = yieldChk.Checked;
            working.beep_feedback = beepChk.Checked;
            working.switch_mic = switchMicChk.Checked;
            working.talk_mic = talkMicCombo.SelectedIndex <= 0 ? "" : talkMicCombo.SelectedItem.ToString();
            working.restore_mic = restoreMicCombo.SelectedIndex <= 0 ? "" : restoreMicCombo.SelectedItem.ToString();
            working.mic_settle_ms = (int)micSettleNum.Value;
            working.send_settle_ms = (int)sendSettleNum.Value;

            ctx.ApplyAndSaveConfig(working);
            Close();
        }
    }

    internal class BridgeContext : ApplicationContext
    {
        private readonly string configPath;
        private DateTime lastConfigWriteUtc = DateTime.MinValue;
        private AppConfig cfg;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem switchMicItem;
        private readonly ToolStripMenuItem yieldPlayingItem;
        private readonly Win32.LowLevelKeyboardProc hookProc;
        private IntPtr hookId = IntPtr.Zero;
        private readonly SynchronizationContext uiCtx;

        private readonly Form smtcHost;
        private SystemMediaTransportControls smtc;
        private GlobalSystemMediaTransportControlsSessionManager sessionMgr;
        private readonly System.Windows.Forms.Timer pollTimer;
        private bool smtcActive = false;
        private string smtcButtonSig = "";
        private readonly string selfExeName;
        private int tickCount = 0;

        private uint lastTriggerTick = 0;
        private uint lastSendTick = 0;
        private uint lastPlayTapDedupTick = 0;
        private long lastTapTick = 0;

        private bool isRecording = false;
        private AppProfile recordingProfile = null;
        private IntPtr recordingHwnd = IntPtr.Zero;
        private string prevCaptureId = "";

        private Action<int> gestureRecordCallback = null;
        private SettingsForm settingsForm = null;

        public BridgeContext(string exeDir, string customConfigPath, bool openSettingsOnStart)
        {
            uiCtx = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            configPath = string.IsNullOrEmpty(customConfigPath) ? Path.Combine(exeDir, "config.json") : customConfigPath;
            cfg = LoadConfig();
            if (!File.Exists(configPath)) SaveConfig();

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("状态：待机（等待目标窗口）") { Enabled = false };
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("打开设置（手势 / 麦克风 / 软件规则）...", null, (s, e) => OpenSettings());

            switchMicItem = new ToolStripMenuItem("说话时自动切换麦克风") { Checked = cfg.switch_mic };
            switchMicItem.Click += (s, e) =>
            {
                cfg.switch_mic = !cfg.switch_mic;
                switchMicItem.Checked = cfg.switch_mic;
                if (!cfg.switch_mic && isRecording) RestoreMic();
                SaveConfig();
            };
            menu.Items.Add(switchMicItem);

            yieldPlayingItem = new ToolStripMenuItem("后台正在播放时让给播放器（暂停时不让）") { Checked = cfg.yield_when_other_playing };
            yieldPlayingItem.Click += (s, e) =>
            {
                cfg.yield_when_other_playing = !cfg.yield_when_other_playing;
                yieldPlayingItem.Checked = cfg.yield_when_other_playing;
                SaveConfig();
                SyncSmtcState();
            };
            menu.Items.Add(yieldPlayingItem);

            menu.Items.Add("打开配置文件夹", null, (s, e) => Process.Start("explorer.exe", Path.GetDirectoryName(configPath)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => ExitThread());

            tray = new NotifyIcon
            {
                Icon = SystemIcons.Information,
                Text = "HeadsetVoiceBridge",
                ContextMenuStrip = menu,
                Visible = cfg.show_tray_icon
            };
            tray.DoubleClick += (s, e) => OpenSettings();

            hookProc = HookCallback;
            using (var cur = Process.GetCurrentProcess())
            using (var mod = cur.MainModule)
            {
                hookId = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, hookProc, Win32.GetModuleHandle(mod.ModuleName), 0);
            }

            selfExeName = Path.GetFileName(Application.ExecutablePath);
            smtcHost = new Form { Text = "HeadsetVoiceBridge", ShowInTaskbar = false, Width = 1, Height = 1 };
            InitSmtc();

            pollTimer = new System.Windows.Forms.Timer { Interval = 250 };
            pollTimer.Tick += (s, e) => OnPollTick();
            pollTimer.Start();
            SyncSmtcState();

            if (openSettingsOnStart)
                uiCtx.Post(_ => OpenSettings(), null);
        }

        private void OnPollTick()
        {
            tickCount++;
            if (tickCount % 4 == 0) ReloadIfConfigChanged();
            SyncSmtcState();
        }

        private void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }
            settingsForm = new SettingsForm(this, cfg);
            settingsForm.Show();
            settingsForm.Activate();
        }

        public void StartGestureRecord(Action<int> cb)
        {
            gestureRecordCallback = cb;
            // Temporarily enable SMTC capture so Bluetooth headsets deliver gestures while recording
            if (smtc != null)
            {
                try
                {
                    smtc.IsPreviousEnabled = true;
                    smtc.IsNextEnabled = true;
                    smtc.IsPlayEnabled = true;
                    smtc.IsPauseEnabled = true;
                    smtc.IsEnabled = true;
                    smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                    smtcActive = true;
                    smtcButtonSig = "REC";
                }
                catch { }
            }
        }

        public void CancelGestureRecord()
        {
            gestureRecordCallback = null;
            SyncSmtcState();
        }

        public void ApplyAndSaveConfig(AppConfig updated)
        {
            cfg = updated;
            switchMicItem.Checked = cfg.switch_mic;
            yieldPlayingItem.Checked = cfg.yield_when_other_playing;
            tray.Visible = cfg.show_tray_icon;
            SaveConfig();
            SyncSmtcState();
        }

        private AppConfig LoadConfig()
        {
            try
            {
                if (File.Exists(configPath))
                {
                    lastConfigWriteUtc = File.GetLastWriteTimeUtc(configPath);
                    var js = new JavaScriptSerializer();
                    var loaded = js.Deserialize<AppConfig>(File.ReadAllText(configPath, Encoding.UTF8));
                    if (loaded != null)
                    {
                        if (loaded.profiles == null) loaded.profiles = new List<AppProfile>();
                        return loaded;
                    }
                }
            }
            catch { }
            return AppConfig.CreateDefault();
        }

        private void ReloadIfConfigChanged()
        {
            try
            {
                if (!File.Exists(configPath)) return;
                var w = File.GetLastWriteTimeUtc(configPath);
                if (w > lastConfigWriteUtc)
                {
                    cfg = LoadConfig();
                    switchMicItem.Checked = cfg.switch_mic;
                    yieldPlayingItem.Checked = cfg.yield_when_other_playing;
                    tray.Visible = cfg.show_tray_icon;
                    SyncSmtcState();
                }
            }
            catch { }
        }

        private void SaveConfig()
        {
            try
            {
                var js = new JavaScriptSerializer();
                string dir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(configPath, js.Serialize(cfg), Encoding.UTF8);
                lastConfigWriteUtc = File.GetLastWriteTimeUtc(configPath);
            }
            catch { }
        }

        private void InitSmtc()
        {
            try
            {
                var factory = WindowsRuntimeMarshal.GetActivationFactory(typeof(SystemMediaTransportControls));
                var interop = (ISystemMediaTransportControlsInterop)factory;
                var riid = new Guid("99fa3ff4-1742-42a6-902e-087d41f965ec");
                object raw;
                interop.GetForWindow(smtcHost.Handle, ref riid, out raw);
                smtc = (SystemMediaTransportControls)raw;
                smtc.IsEnabled = false;
                smtc.ButtonPressed += OnSmtcButtonPressed;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        while (op.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(15);
                        if (op.Status == Windows.Foundation.AsyncStatus.Completed)
                            sessionMgr = op.GetResults();
                    }
                    catch { }
                });
            }
            catch
            {
                smtc = null;
            }
        }

        private void OnSmtcButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            int vk = 0;
            if (args.Button == SystemMediaTransportControlsButton.Previous) vk = Win32.VK_MEDIA_PREV_TRACK;
            else if (args.Button == SystemMediaTransportControlsButton.Next) vk = Win32.VK_MEDIA_NEXT_TRACK;
            else if (args.Button == SystemMediaTransportControlsButton.Play || args.Button == SystemMediaTransportControlsButton.Pause)
                vk = Win32.VK_MEDIA_PLAY_PAUSE;
            if (vk == 0) return;

            uiCtx.Post(_ =>
            {
                if (gestureRecordCallback != null)
                {
                    var cb = gestureRecordCallback;
                    gestureRecordCallback = null;
                    SyncSmtcState();
                    cb(vk);
                    return;
                }
                if (ShouldHandleNow() != null)
                    DispatchMediaVk(vk);
            }, null);
        }

        private bool HasOtherPlayingSession()
        {
            var mgr = sessionMgr;
            if (mgr == null) return false;
            try
            {
                foreach (var s in mgr.GetSessions())
                {
                    string appId = s.SourceAppUserModelId ?? "";
                    if (!string.IsNullOrEmpty(selfExeName) && appId.IndexOf(selfExeName, StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    if (appId.IndexOf("HeadsetVoiceBridge", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    var pb = s.GetPlaybackInfo();
                    if (pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private AppProfile MatchForegroundProfile()
        {
            IntPtr fg = Win32.GetForegroundWindow();
            if (fg == IntPtr.Zero || Win32.IsIconic(fg)) return null;
            string pn = Win32.GetProcessName(fg);
            if (string.IsNullOrEmpty(pn)) return null;
            foreach (var p in cfg.profiles)
            {
                if (!p.enabled || string.IsNullOrEmpty(p.process)) continue;
                if (string.Equals(pn, p.process, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return null;
        }

        private AppProfile ShouldHandleNow()
        {
            if (isRecording && recordingProfile != null) return recordingProfile;
            var prof = MatchForegroundProfile();
            if (prof == null) return null;
            if (cfg.yield_when_other_playing && HasOtherPlayingSession()) return null;
            return prof;
        }

        private void SyncSmtcState()
        {
            if (smtc == null || gestureRecordCallback != null) return;
            try
            {
                var prof = ShouldHandleNow();
                bool want = cfg.smtc_takeover && prof != null;
                int targetVk = Win32.TriggerToVk(cfg.trigger, cfg.trigger_vk);
                int sendVk = Win32.TriggerToVk(cfg.send_trigger, cfg.send_trigger_vk);
                bool wantPrev = (targetVk == Win32.VK_MEDIA_PREV_TRACK || sendVk == Win32.VK_MEDIA_PREV_TRACK);
                bool wantNext = (targetVk == Win32.VK_MEDIA_NEXT_TRACK || sendVk == Win32.VK_MEDIA_NEXT_TRACK);
                bool wantPlay = (targetVk == Win32.VK_MEDIA_PLAY_PAUSE || sendVk == Win32.VK_MEDIA_PLAY_PAUSE);
                string sig = (wantPrev ? "1" : "0") + (wantNext ? "1" : "0") + (wantPlay ? "1" : "0") + (prof != null ? prof.name : "");

                if (want)
                {
                    if (!smtcActive || smtcButtonSig != sig)
                    {
                        smtc.IsPreviousEnabled = wantPrev;
                        smtc.IsNextEnabled = wantNext;
                        smtc.IsPlayEnabled = wantPlay;
                        smtc.IsPauseEnabled = wantPlay;
                        smtc.IsEnabled = true;
                        smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                        smtc.DisplayUpdater.Type = MediaPlaybackType.Music;
                        smtc.DisplayUpdater.MusicProperties.Title = (prof.name ?? "Voice") + " 语音控制";
                        smtc.DisplayUpdater.Update();
                        smtcActive = true;
                        smtcButtonSig = sig;
                    }
                    if (!isRecording)
                        statusItem.Text = "状态：已接管 — " + (prof.name ?? prof.process);
                }
                else
                {
                    if (smtcActive)
                    {
                        smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
                        smtc.IsEnabled = false;
                        smtcActive = false;
                        smtcButtonSig = "";
                    }
                    if (!isRecording)
                        statusItem.Text = "状态：待机（等待目标窗口）";
                }
            }
            catch { }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)Win32.WM_KEYDOWN || wParam == (IntPtr)Win32.WM_SYSKEYDOWN))
            {
                var info = (Win32.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32.KBDLLHOOKSTRUCT));
                int vk = (int)info.vkCode;

                if (gestureRecordCallback != null)
                {
                    var cb = gestureRecordCallback;
                    gestureRecordCallback = null;
                    uiCtx.Post(_ =>
                    {
                        SyncSmtcState();
                        cb(vk);
                    }, null);
                    return (IntPtr)1;
                }

                int targetVk = Win32.TriggerToVk(cfg.trigger, cfg.trigger_vk);
                int sendVk = Win32.TriggerToVk(cfg.send_trigger, cfg.send_trigger_vk);
                if (sendVk > 0 && sendVk != targetVk && vk == sendVk)
                {
                    if (ShouldHandleNow() == null)
                        return Win32.CallNextHookEx(hookId, nCode, wParam, lParam);
                    uiCtx.Post(_ => DispatchMediaVk(vk), null);
                    return (IntPtr)1;
                }
                if (targetVk > 0 && vk == targetVk)
                {
                    if (ShouldHandleNow() == null)
                        return Win32.CallNextHookEx(hookId, nCode, wParam, lParam);
                    uiCtx.Post(_ => DispatchMediaVk(vk), null);
                    if (cfg.trigger == "double_play_pause" && cfg.trigger_vk == 0)
                        return Win32.CallNextHookEx(hookId, nCode, wParam, lParam);
                    return (IntPtr)1;
                }
            }
            return Win32.CallNextHookEx(hookId, nCode, wParam, lParam);
        }

        private void DispatchMediaVk(int vk)
        {
            uint now = unchecked((uint)Environment.TickCount);
            int targetVk = Win32.TriggerToVk(cfg.trigger, cfg.trigger_vk);
            int sendVk = Win32.TriggerToVk(cfg.send_trigger, cfg.send_trigger_vk);

            if (sendVk > 0 && sendVk != targetVk && vk == sendVk)
            {
                if (unchecked(now - lastSendTick) < 250) return;
                lastSendTick = now;
                SendAction();
                return;
            }
            if (targetVk > 0 && vk == targetVk)
            {
                if (cfg.trigger == "double_play_pause" && cfg.trigger_vk == 0)
                {
                    if (unchecked(now - lastPlayTapDedupTick) < 120) return;
                    lastPlayTapDedupTick = now;
                    long tick = Environment.TickCount & 0x7FFFFFFF;
                    long delta = tick - lastTapTick;
                    if (delta > 120 && delta <= cfg.double_press_ms)
                    {
                        lastTapTick = 0;
                        ToggleVoice();
                    }
                    else
                    {
                        lastTapTick = tick;
                    }
                    return;
                }
                if (unchecked(now - lastTriggerTick) < 250) return;
                lastTriggerTick = now;
                ToggleVoice();
            }
        }

        private void BeepAsync(bool starting)
        {
            if (!cfg.beep_feedback) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (starting) { Console.Beep(880, 90); Console.Beep(1320, 110); }
                    else { Console.Beep(980, 90); Console.Beep(620, 130); }
                }
                catch { }
            });
        }

        private void ToggleVoice()
        {
            if (!isRecording)
            {
                var prof = ShouldHandleNow();
                if (prof == null) return;
                recordingProfile = prof;
                recordingHwnd = Win32.GetForegroundWindow();
                if (recordingHwnd == IntPtr.Zero) recordingHwnd = Win32.FindProcessWindow(prof.process);
                isRecording = true;

                bool switched = false;
                if (cfg.switch_mic && !string.IsNullOrEmpty(cfg.talk_mic))
                {
                    prevCaptureId = AudioHelper.GetDefaultCapture().Key;
                    string talkId = AudioHelper.FindCaptureId(cfg.talk_mic);
                    if (!string.IsNullOrEmpty(talkId))
                        switched = AudioHelper.SetDefaultCapture(talkId);
                }

                if (recordingHwnd != IntPtr.Zero)
                {
                    Win32.ForceForeground(recordingHwnd);
                    Thread.Sleep(switched ? Math.Max(0, cfg.mic_settle_ms) : 80);
                    Win32.SendHotkey(prof.start_hotkey);
                }
                statusItem.Text = "状态：正在说话 — " + (prof.name ?? prof.process);
                BeepAsync(true);
            }
            else
            {
                var prof = recordingProfile;
                var hwnd = recordingHwnd != IntPtr.Zero ? recordingHwnd : (prof != null ? Win32.FindProcessWindow(prof.process) : IntPtr.Zero);
                isRecording = false;
                recordingProfile = null;
                recordingHwnd = IntPtr.Zero;

                if (prof != null && hwnd != IntPtr.Zero)
                {
                    Win32.ForceForeground(hwnd);
                    Thread.Sleep(60);
                    string stopKey = string.IsNullOrEmpty(prof.stop_hotkey) ? prof.start_hotkey : prof.stop_hotkey;
                    Win32.SendHotkey(stopKey);
                }
                RestoreMic();
                BeepAsync(false);
                if (cfg.auto_send_on_stop && prof != null && !string.IsNullOrEmpty(prof.send_key))
                    ScheduleSendKey(hwnd, prof.send_key, Math.Max(100, cfg.send_settle_ms));
                SyncSmtcState();
            }
        }

        private void SendAction()
        {
            if (isRecording)
            {
                var prof = recordingProfile;
                var hwnd = recordingHwnd != IntPtr.Zero ? recordingHwnd : (prof != null ? Win32.FindProcessWindow(prof.process) : IntPtr.Zero);
                isRecording = false;
                recordingProfile = null;
                recordingHwnd = IntPtr.Zero;

                if (prof != null && hwnd != IntPtr.Zero)
                {
                    Win32.ForceForeground(hwnd);
                    Thread.Sleep(60);
                    string stopKey = string.IsNullOrEmpty(prof.stop_hotkey) ? prof.start_hotkey : prof.stop_hotkey;
                    Win32.SendHotkey(stopKey);
                }
                RestoreMic();
                BeepAsync(false);
                if (prof != null && !string.IsNullOrEmpty(prof.send_key))
                    ScheduleSendKey(hwnd, prof.send_key, Math.Max(100, cfg.send_settle_ms));
                SyncSmtcState();
            }
            else
            {
                var prof = ShouldHandleNow();
                if (prof == null || string.IsNullOrEmpty(prof.send_key)) return;
                IntPtr hwnd = Win32.GetForegroundWindow();
                ScheduleSendKey(hwnd, prof.send_key, 60);
            }
        }

        private void ScheduleSendKey(IntPtr hwnd, string sendKey, int delayMs)
        {
            if (string.IsNullOrEmpty(sendKey) || sendKey.ToLowerInvariant() == "none") return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(delayMs);
                if (hwnd != IntPtr.Zero)
                {
                    Win32.ForceForeground(hwnd);
                    Thread.Sleep(50);
                }
                Win32.SendHotkey(sendKey);
            });
        }

        private void RestoreMic()
        {
            if (!cfg.switch_mic) return;
            string restoreId = "";
            if (!string.IsNullOrEmpty(cfg.restore_mic))
                restoreId = AudioHelper.FindCaptureId(cfg.restore_mic);
            if (string.IsNullOrEmpty(restoreId))
                restoreId = prevCaptureId;
            if (!string.IsNullOrEmpty(restoreId))
                AudioHelper.SetDefaultCapture(restoreId);
        }

        protected override void ExitThreadCore()
        {
            if (pollTimer != null) { pollTimer.Stop(); pollTimer.Dispose(); }
            if (smtc != null)
            {
                try
                {
                    smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
                    smtc.IsEnabled = false;
                    smtc.ButtonPressed -= OnSmtcButtonPressed;
                }
                catch { }
                smtc = null;
            }
            if (smtcHost != null) smtcHost.Dispose();
            if (isRecording) { isRecording = false; RestoreMic(); }
            if (hookId != IntPtr.Zero) { Win32.UnhookWindowsHookEx(hookId); hookId = IntPtr.Zero; }
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private static void WriteCli(string text)
        {
            AttachConsole(-1);
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            Console.WriteLine(text);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string customConfig = "";
            bool openSettings = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--config" && i + 1 < args.Length) { customConfig = args[++i]; }
                else if (args[i] == "--settings") { openSettings = true; }
                else if (args[i] == "--list-mics")
                {
                    var def = AudioHelper.GetDefaultCapture();
                    var sb = new StringBuilder();
                    foreach (var d in AudioHelper.ListActiveCaptureDevices())
                        sb.AppendLine((d.Key == def.Key ? "* " : "  ") + d.Value);
                    WriteCli(sb.ToString().TrimEnd());
                    return 0;
                }
                else if (args[i] == "--list-windows")
                {
                    WriteCli(string.Join("\r\n", Win32.ListWindowProcesses().ToArray()));
                    return 0;
                }
                else if (args[i] == "--test-smtc")
                {
                    var form = new Form { Text = "SMTC SelfTest", ShowInTaskbar = false };
                    var f = WindowsRuntimeMarshal.GetActivationFactory(typeof(SystemMediaTransportControls));
                    var interop = (ISystemMediaTransportControlsInterop)f;
                    var riid = new Guid("99fa3ff4-1742-42a6-902e-087d41f965ec");
                    object raw;
                    interop.GetForWindow(form.Handle, ref riid, out raw);
                    var smtc = (SystemMediaTransportControls)raw;
                    smtc.IsEnabled = true;
                    smtc.IsPreviousEnabled = true;
                    smtc.IsNextEnabled = true;
                    smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                    smtc.DisplayUpdater.Type = MediaPlaybackType.Music;
                    smtc.DisplayUpdater.MusicProperties.Title = "HeadsetVoiceBridge Test";
                    smtc.DisplayUpdater.Update();
                    Thread.Sleep(200);
                    var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    while (op.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(10);
                    var cur = op.GetResults().GetCurrentSession();
                    string app = cur != null ? cur.SourceAppUserModelId : "(null)";
                    smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
                    smtc.IsEnabled = false;
                    form.Dispose();
                    WriteCli("SMTC_TEST_CURRENT=" + app);
                    return app.IndexOf("HeadsetVoiceBridge", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
                }
            }

            bool created;
            using (var mutex = new Mutex(true, "Local\\HeadsetVoiceBridge_SingleInstance", out created))
            {
                if (!created)
                {
                    if (openSettings)
                        MessageBox.Show("HeadsetVoiceBridge 已在后台运行，请双击右下角托盘图标打开设置。", "HeadsetVoiceBridge",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new BridgeContext(AppDomain.CurrentDomain.BaseDirectory, customConfig, openSettings));
                return 0;
            }
        }
    }
}
