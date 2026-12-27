#if ATLAS_SELFTEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using CryoKit.Minimap;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using ValkoGames.Core.Players;

namespace CryoAtlas.Dev;

/// <summary>Development-only file-driven test harness. Never included in Release builds.</summary>
public sealed class AutoTestBehaviour : MonoBehaviour
{
    private string _dir = string.Empty;
    private float _nextPoll;
    private float _nextHeartbeat;
    private string _lastScene = string.Empty;
    private Key? _releaseKey;
    private int _releaseFrame;
    private bool _mouseDown;
    private int _mouseReleaseFrame;
    private Vector2 _mousePosition;
    private bool _lookPendingRelease;
    private int _lookReleaseFrame;
    private readonly Dictionary<Key, bool> _observedKeys = new();

    public AutoTestBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        if (_dir.Length == 0)
        {
            _dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "CryoAtlas-dev", "selftest"));
            Directory.CreateDirectory(_dir);
            Log("harness started; screen=" + Screen.width + "x" + Screen.height);
        }

        string scene = SceneManager.GetActiveScene().name ?? string.Empty;
        if (scene != _lastScene)
        {
            _lastScene = scene;
            Log("scene='" + scene + "'");
        }

        if (Time.unscaledTime >= _nextHeartbeat)
        {
            _nextHeartbeat = Time.unscaledTime + 2f;
            Log("heartbeat scene='" + scene + "' " + DescribePlayer() + " " + DescribeMap());
        }

        var probeKeyboard = Keyboard.current;
        if (probeKeyboard != null)
        {
            foreach (Key observed in new[] { Key.W, Key.M, Key.F6, Key.F })
            {
                bool down = probeKeyboard[observed].isPressed;
                bool wasPressed = probeKeyboard[observed].wasPressedThisFrame;
                _observedKeys.TryGetValue(observed, out bool previous);
                if (down != previous || wasPressed)
                {
                    Log("probe key " + observed + " isPressed=" + down + " wasPressedThisFrame=" + wasPressed);
                    _observedKeys[observed] = down;
                }
            }
        }

        if (_releaseKey.HasValue && Time.frameCount >= _releaseFrame)
        {
            var kb = Keyboard.current;
            if (kb != null) InputSystem.QueueStateEvent(kb, new KeyboardState());
            OsKeyUp(_releaseKey.Value);
            Log("released key " + _releaseKey.Value);
            _releaseKey = null;
        }
        if (_mouseDown && Time.frameCount >= _mouseReleaseFrame)
        {
            ReleaseMouse();
        }
        if (_lookPendingRelease && Time.frameCount >= _lookReleaseFrame)
        {
            _lookPendingRelease = false;
            var lookMouse = Mouse.current;
            if (lookMouse != null) InputSystem.QueueStateEvent(lookMouse, new MouseState { position = _mousePosition, delta = Vector2.zero });
        }

        if (Time.unscaledTime < _nextPoll) return;
        _nextPoll = Time.unscaledTime + 0.1f;
        string cmdPath = Path.Combine(_dir, "command.txt");
        if (!File.Exists(cmdPath)) return;
        string cmd = File.ReadAllText(cmdPath).Trim();
        try { File.Delete(cmdPath); } catch { }
        Handle(cmd);
    }

    private void Handle(string cmd)
    {
        Log("command: " + cmd);
        string[] p = cmd.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) return;
        switch (p[0].ToLowerInvariant())
        {
            case "capture":
                if (p.Length >= 2)
                {
                    string name = Path.GetFileName(p[1]);
                    string path = Path.Combine(_dir, name);
                    try
                    {
                        CaptureWindow(path);
                    }
                    catch (Exception ex)
                    {
                        Log("capture failed: " + ex);
                    }
                }
                break;
            case "key":
                if (p.Length >= 2 && Enum.TryParse<Key>(p[1], true, out Key key))
                {
                    var kb = Keyboard.current;
                    if (kb != null)
                    {
                        InputSystem.QueueStateEvent(kb, new KeyboardState(key));
                        OsKeyDown(key);
                        _releaseKey = key;
                        _releaseFrame = Time.frameCount + 3;
                        Log("pressed key " + key);
                    }
                }
                break;
            case "hold":
                if (p.Length >= 3 && Enum.TryParse<Key>(p[1], true, out Key heldKey) && int.TryParse(p[2], out int frames))
                {
                    var kb = Keyboard.current;
                    if (kb != null)
                    {
                        InputSystem.QueueStateEvent(kb, new KeyboardState(heldKey));
                        OsKeyDown(heldKey);
                        _releaseKey = heldKey;
                        _releaseFrame = Time.frameCount + Math.Max(1, frames);
                        Log("holding key " + heldKey + " for " + frames + " frames");
                    }
                }
                break;
            case "look":
                if (p.Length >= 3 && float.TryParse(p[1], out float dx) && float.TryParse(p[2], out float dy))
                {
                    var lookMouse = Mouse.current;
                    if (lookMouse != null)
                    {
                        InputSystem.QueueStateEvent(lookMouse, new MouseState { position = _mousePosition, delta = new Vector2(dx, dy) });
                        _lookPendingRelease = true;
                        _lookReleaseFrame = Time.frameCount + 1;
                        Log("mouse delta " + dx + "," + dy);
                    }
                }
                break;
            case "click":
                if (p.Length >= 3 && float.TryParse(p[1], out float x) && float.TryParse(p[2], out float y))
                {
                    MouseClick(x, y);
                }
                break;
            case "state":
                Log("state " + DescribeMap());
                break;
            case "tp":
                if (p.Length >= 4 && float.TryParse(p[1], out float tx) && float.TryParse(p[2], out float ty) && float.TryParse(p[3], out float tz))
                {
                    try
                    {
                        var player = Player.Local;
                        if (player != null && player.transform != null)
                        {
                            player.transform.position = new Vector3(tx, ty, tz);
                            Log("teleport requested to " + tx + "," + ty + "," + tz);
                        }
                        else Log("teleport failed: no local player");
                    }
                    catch (Exception ex) { Log("teleport error: " + ex); }
                }
                break;
            case "quit":
                Application.Quit();
                break;
            default:
                Log("unknown command");
                break;
        }
    }

    private void MouseClick(float topX, float topY)
    {
        var mouse = Mouse.current;
        if (mouse == null) { Log("no mouse"); return; }
        _mousePosition = new Vector2(topX, Screen.height - 1f - topY);
        InputSystem.QueueStateEvent(mouse, new MouseState { position = _mousePosition }.WithButton(MouseButton.Left));
        _mouseDown = true;
        _mouseReleaseFrame = Time.frameCount + 4;
        Log("mouse click at " + topX + "," + topY + " => input " + _mousePosition);
    }

    private void ReleaseMouse()
    {
        _mouseDown = false;
        var mouse = Mouse.current;
        if (mouse != null) InputSystem.QueueStateEvent(mouse, new MouseState { position = _mousePosition });
        Log("mouse released");
    }

    private string DescribeMap()
    {
        try
        {
            var all = Resources.FindObjectsOfTypeAll<MinimapBehaviour>();
            Log("behaviours=" + all.Length);
            if (all.Length == 0) return "no minimap behaviour";
            object b = all[0];
            FieldInfo mapField = typeof(MinimapBehaviour).GetField("_map", BindingFlags.NonPublic | BindingFlags.Instance)!;
            object map = mapField.GetValue(b)!;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            bool has = (bool)map.GetType().GetProperty("HasMap", flags)!.GetValue(map)!;
            string header = (string)map.GetType().GetProperty("HeaderText", flags)!.GetValue(map)!;
            string footer = (string)map.GetType().GetProperty("FooterText", flags)!.GetValue(map)!;
            int level = (int)map.GetType().GetProperty("CurrentLevelIndex", flags)!.GetValue(map)!;
            FieldInfo visible = typeof(MinimapBehaviour).GetField("_visible", BindingFlags.NonPublic | BindingFlags.Instance)!;
            bool vis = (bool)visible.GetValue(b)!;
            return "hasMap=" + has + " visible=" + vis + " level=" + level + " header='" + header + "' footer='" + footer + "'";
        }
        catch (Exception ex)
        {
            return "map describe error: " + ex.Message;
        }
    }

    private static string DescribePlayer()
    {
        try
        {
            var player = Player.Local;
            if (player == null) return "player=null";
            Transform t = player.transform;
            if (t == null) return "player.transform=null";
            Vector3 p = t.position;
            Vector3 e = t.eulerAngles;
            return "pos=(" + p.x.ToString("0.00") + "," + p.y.ToString("0.00") + "," + p.z.ToString("0.00") + ") yaw=" + e.y.ToString("0.0") + " pitch=" + e.x.ToString("0.0");
        }
        catch (Exception ex)
        {
            return "player error: " + ex.Message;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GdiRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out GdiRect rect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

    private static byte VirtualKey(Key key)
    {
        string name = key.ToString();
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (byte)c;
        }
        if (name.Length >= 2 && name[0] == 'F' && int.TryParse(name.Substring(1), out int fn) && fn >= 1 && fn <= 12)
        {
            return (byte)(0x70 + fn - 1);
        }
        switch (key)
        {
            case Key.Space: return 0x20;
            case Key.Enter: return 0x0D;
            case Key.Escape: return 0x1B;
            case Key.Tab: return 0x09;
            case Key.Backspace: return 0x08;
            case Key.LeftShift: return 0xA0;
            default: return 0;
        }
    }

    private static void OsKeyDown(Key key)
    {
        byte vk = VirtualKey(key);
        if (vk != 0) keybd_event(vk, 0, 0, UIntPtr.Zero);
    }

    private static void OsKeyUp(Key key)
    {
        byte vk = VirtualKey(key);
        if (vk != 0) keybd_event(vk, 0, 2, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr dst, int x, int y, int width, int height, IntPtr src, int sx, int sy, uint rop);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BitmapInfoHeader info, uint usage);

    private void CaptureWindow(string path)
    {
        IntPtr hwnd = Process.GetCurrentProcess().MainWindowHandle;
        if (hwnd == IntPtr.Zero) hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) { Log("capture failed: no window handle"); return; }
        if (!GetWindowRect(hwnd, out GdiRect r)) { Log("capture failed: GetWindowRect"); return; }
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w <= 0 || h <= 0) { Log("capture failed: empty window " + w + "x" + h); return; }
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = CreateCompatibleBitmap(screenDc, w, h);
        IntPtr old = SelectObject(memDc, hBitmap);
        bool printed = PrintWindow(hwnd, memDc, 2);
        bool blitted = false;
        if (!printed) blitted = BitBlt(memDc, 0, 0, w, h, screenDc, r.Left, r.Top, 0x00CC0020);
        SelectObject(memDc, old);
        Log("GDI capture hwnd=" + hwnd + " rect=" + w + "x" + h + " printed=" + printed + " blitted=" + blitted);
        var info = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = w,
            Height = -h,
            Planes = 1,
            BitCount = 32,
            Compression = 0,
        };
        var pixels = new byte[w * h * 4];
        int lines = GetDIBits(memDc, hBitmap, 0, (uint)h, pixels, ref info, 0);
        DeleteObject(hBitmap);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
        if (lines <= 0) { Log("capture failed: GetDIBits lines=" + lines); return; }
        long rgbSum = 0;
        for (int i = 0; i < pixels.Length; i += 4) rgbSum += pixels[i] + pixels[i + 1] + pixels[i + 2];
        Log("pixels=" + pixels.Length + " lines=" + lines + " rgbMean=" + (rgbSum / (pixels.Length * 0.75)).ToString("0.0"));
        // Save raw top-down BGRA pixels. Conversion to PNG is done outside the
        // game so the test harness never calls any additional Unity graphics API.
        File.WriteAllBytes(path + ".bgra", pixels);
        File.WriteAllText(path + ".size.txt", w + " " + h);
        Log("raw capture saved " + path + ".bgra bytes=" + pixels.Length + " size=" + w + "x" + h);
    }

    private static void Log(string text)
    {
        try
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "CryoAtlas-dev", "selftest"));
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "diag.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + "\n");
        }
        catch { }
    }
}
#endif
