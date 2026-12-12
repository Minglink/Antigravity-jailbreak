// AgArmor — Unified Control Center & Setup for Antigravity (Windows 10/11, .NET Framework 4.8, C# 5)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AgArmorApp
{
    public class AppOptions
    {
        public string InstallDir;
        public bool AutostartProxy;
        public bool FreezeUpdates;
        public bool ShowBadge;
        public bool DarkTheme;
        public bool ComfortaaFont;
        public bool SafeStepsAnalogue;
        public bool ProxyOnly;
        public bool LaunchAndVerify;
        public int ProxyPort;
        public string UpstreamProxy;
    }

    public static class Program
    {
        public const string AppVersion = "2.2.0";
        public const string RepoUrl = "https://github.com/BlackPure/AgArmor";
        public const string PayloadResource = "AgArmor.payload.zip";
        public const string AgPatchResource = "AgArmor.agpatch.exe";
        public const string AvatarResource = "AgArmor.avatar.png";
        public const string FontRegularRes = "AgArmor.font.regular.ttf";
        public const string FontSemiBoldRes = "AgArmor.font.semibold.ttf";
        public const string FontBoldRes = "AgArmor.font.bold.ttf";

        [STAThread]
        public static int Main(string[] args)
        {
            string previewOut = null;
            string forcedLang = null;
            int startTab = 0;
            int expandHint = -1;
            bool selfCheck = false;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (a == "--self-check") selfCheck = true;
                    else if (a == "--render-preview" && i + 1 < args.Length) { previewOut = args[++i]; }
                    else if (a.StartsWith("--render-preview=")) { previewOut = a.Substring("--render-preview=".Length); }
                    else if (a.StartsWith("--lang=")) { forcedLang = a.Substring("--lang=".Length).ToLowerInvariant(); }
                    else if (a == "--tab=log" || a == "--tab=activity") { startTab = 1; }
                    else if (a.StartsWith("--expand-hint=")) { int.TryParse(a.Substring("--expand-hint=".Length), out expandHint); }
                }

                if (selfCheck) return RunSelfCheck();

                Theme.InitFonts();

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;

                bool startRu = forcedLang != null
                    ? (forcedLang == "ru")
                    : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase);

                MainWindow win = new MainWindow(startRu, previewOut != null, startTab, expandHint);
                app.MainWindow = win;

                if (previewOut != null)
                {
                    win.SchedulePreviewCapture(previewOut);
                    app.Run(win);
                    return 0;
                }

                app.Run(win);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    if (previewOut != null || selfCheck) Console.Error.WriteLine(ex.ToString());
                    else MessageBox.Show("AgArmor failed to start:\n\n" + ex.Message, "AgArmor", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
                return 1;
            }
        }

        private static int RunSelfCheck()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream ps = asm.GetManifestResourceStream(PayloadResource))
            using (Stream ap = asm.GetManifestResourceStream(AgPatchResource))
            using (Stream av = asm.GetManifestResourceStream(AvatarResource))
            using (Stream fr = asm.GetManifestResourceStream(FontRegularRes))
            using (Stream fb = asm.GetManifestResourceStream(FontBoldRes))
            {
                if (ps == null || ps.Length < 10000) { Console.Error.WriteLine("MISSING_PAYLOAD"); return 2; }
                if (ap == null || ap.Length < 10000) { Console.Error.WriteLine("MISSING_AGPATCH"); return 7; }
                if (av == null || av.Length < 1000) { Console.Error.WriteLine("MISSING_AVATAR"); return 3; }
                if (fr == null || fr.Length < 10000 || fb == null || fb.Length < 10000) { Console.Error.WriteLine("MISSING_FONTS"); return 6; }
            }

            Theme.InitFonts();

            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "agarmor-check-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                CoreEngine.ExtractPayload(tmp, delegate(string m) { });
                if (!File.Exists(System.IO.Path.Combine(tmp, "bin", "agarmor.mjs")))
                {
                    Console.Error.WriteLine("MISSING_CLI_AFTER_EXTRACT");
                    return 4;
                }
                if (!File.Exists(System.IO.Path.Combine(tmp, "tools", "agpatch.exe")))
                {
                    Console.Error.WriteLine("MISSING_AGPATCH_AFTER_EXTRACT");
                    return 8;
                }
                AppOptions opts = new AppOptions();
                opts.InstallDir = tmp;
                opts.AutostartProxy = true;
                opts.FreezeUpdates = false;
                opts.ShowBadge = true;
                opts.DarkTheme = true;
                opts.ComfortaaFont = true;
                opts.SafeStepsAnalogue = true;
                opts.ProxyOnly = false;
                opts.LaunchAndVerify = false;
                opts.ProxyPort = 50222;
                opts.UpstreamProxy = "http://127.0.0.1:7897";
                CoreEngine.ApplyConfig(tmp, opts);

                string cfgJson = File.ReadAllText(System.IO.Path.Combine(tmp, "agarmor.config.json"), Encoding.UTF8);
                if (!cfgJson.Contains("50222") || !cfgJson.Contains("7897") || !cfgJson.Contains("#0b1020") || !cfgJson.Contains("disableNative") || !cfgJson.Contains("analogue"))
                {
                    Console.Error.WriteLine("CONFIG_PATCH_MISMATCH");
                    return 5;
                }
                Console.WriteLine("SETUP_SELFCHECK_OK");
                return 0;
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }

    public static class Theme
    {
        public static FontFamily UiFont = new FontFamily("Comfortaa, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas, Courier New");

        public static void InitFonts()
        {
            try
            {
                string cacheDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AgArmor", "fonts-v1");
                Directory.CreateDirectory(cacheDir);
                ExtractFont(Program.FontRegularRes, System.IO.Path.Combine(cacheDir, "Comfortaa-Regular.ttf"));
                ExtractFont(Program.FontSemiBoldRes, System.IO.Path.Combine(cacheDir, "Comfortaa-SemiBold.ttf"));
                ExtractFont(Program.FontBoldRes, System.IO.Path.Combine(cacheDir, "Comfortaa-Bold.ttf"));
                string uriBase = new Uri(cacheDir + System.IO.Path.DirectorySeparatorChar).AbsoluteUri;
                UiFont = new FontFamily(new Uri(uriBase), "./#Comfortaa");
            }
            catch
            {
                UiFont = new FontFamily("Comfortaa, Segoe UI");
            }
        }

        private static void ExtractFont(string resName, string destPath)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) return;
                if (File.Exists(destPath) && new FileInfo(destPath).Length == s.Length) return;
                using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    s.CopyTo(fs);
                }
            }
        }

        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)(new BrushConverter().ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static Color Hex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        // Clean midnight frosted-glass palette (rendered in WPF Pbgra32 for crisp rounded edges and zero black artifacts)
        public static readonly SolidColorBrush BgCard = Brush("#141E36");
        public static readonly SolidColorBrush BgInput = Brush("#0A0F1F");
        public static readonly SolidColorBrush BgTerminal = Brush("#070B17");
        public static readonly SolidColorBrush BorderSoft = Brush("#368CB4FF");
        public static readonly SolidColorBrush TextPrimary = Brush("#F2F6FF");
        public static readonly SolidColorBrush TextSecondary = Brush("#A7BCE3");
        public static readonly SolidColorBrush TextMuted = Brush("#7A90BA");
        public static readonly SolidColorBrush AccentIce = Brush("#93B7FF");
        public static readonly SolidColorBrush AccentLavender = Brush("#C2B4FF");
        public static readonly SolidColorBrush AccentBlush = Brush("#F2A6C8");
        public static readonly SolidColorBrush StatusOk = Brush("#4ADE80");
        public static readonly SolidColorBrush StatusWarn = Brush("#FBBF24");
        public static readonly SolidColorBrush StatusErr = Brush("#FB7185");
        public static readonly SolidColorBrush StatusIdle = Brush("#64748B");

        public static LinearGradientBrush WindowBackdropBrush()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(1, 1);
            g.GradientStops.Add(new GradientStop(Hex("#FA0B1020"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#FA0D1429"), 0.52));
            g.GradientStops.Add(new GradientStop(Hex("#FA0A0F1E"), 1.0));
            g.Freeze();
            return g;
        }

        public static LinearGradientBrush AccentGradient()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(1, 1);
            g.GradientStops.Add(new GradientStop(Hex("#7DA6FF"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#AE9AFF"), 0.56));
            g.GradientStops.Add(new GradientStop(Hex("#EC9EC4"), 1.0));
            g.Freeze();
            return g;
        }

        public static LinearGradientBrush SidebarGradient()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(0.5, 1);
            g.GradientStops.Add(new GradientStop(Hex("#E8111A33"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#DF141F3E"), 0.48));
            g.GradientStops.Add(new GradientStop(Hex("#EC0D1428"), 1.0));
            g.Freeze();
            return g;
        }

        public static LinearGradientBrush GlassCardBrush()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(0, 1);
            g.GradientStops.Add(new GradientStop(Hex("#B8192647"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#A4121B35"), 0.45));
            g.GradientStops.Add(new GradientStop(Hex("#B00E162C"), 1.0));
            g.Freeze();
            return g;
        }

        public static LinearGradientBrush GlassBorderBrush()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(0, 1);
            g.GradientStops.Add(new GradientStop(Hex("#48FFFFFF"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#2A93B7FF"), 0.30));
            g.GradientStops.Add(new GradientStop(Hex("#1E486094"), 1.0));
            g.Freeze();
            return g;
        }

        public static LinearGradientBrush OuterBorderGradient()
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = new Point(0, 0);
            g.EndPoint = new Point(1, 1);
            g.GradientStops.Add(new GradientStop(Hex("#888FB4FF"), 0.0));
            g.GradientStops.Add(new GradientStop(Hex("#3E476094"), 0.48));
            g.GradientStops.Add(new GradientStop(Hex("#78B29EFF"), 0.82));
            g.GradientStops.Add(new GradientStop(Hex("#90F2A6C8"), 1.0));
            g.Freeze();
            return g;
        }

        public static Style DarkScrollBarStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "<Setter Property='Width' Value='6'/>" +
                "<Setter Property='MinWidth' Value='6'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='ScrollBar'>" +
                "<Grid Background='Transparent' Margin='2,4,0,4'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.Thumb><Thumb Cursor='Hand'><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Border CornerRadius='3' Background='#4593B7FF'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></Grid>" +
                "</ControlTemplate></Setter.Value></Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        public static ControlTemplate ToggleBaseTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>" +
                "<Grid Background='Transparent' Cursor='Hand' Width='44' Height='24'>" +
                "<Border x:Name='TrackOff' Width='44' Height='24' CornerRadius='12' Background='#1E2A47' BorderBrush='#384D7A' BorderThickness='1'/>" +
                "<Border x:Name='TrackOn' Width='44' Height='24' CornerRadius='12' Opacity='0' BorderBrush='#B2C9FF' BorderThickness='1'>" +
                "<Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>" +
                "<GradientStop Color='#7CA6FF' Offset='0'/><GradientStop Color='#B39BFF' Offset='0.60'/><GradientStop Color='#ED9EC4' Offset='1'/>" +
                "</LinearGradientBrush></Border.Background>" +
                "</Border>" +
                "<Ellipse x:Name='Knob' Width='18' Height='18' Fill='#D4E2FF' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='3,0,0,0'>" +
                "<Ellipse.RenderTransform><TranslateTransform x:Name='KnobX' X='0'/></Ellipse.RenderTransform>" +
                "</Ellipse>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static ControlTemplate PillButtonTemplate(string variant)
        {
            bool primary = variant == "primary";
            bool danger = variant == "danger";
            string bg = primary
                ? "<LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#7CA8FF' Offset='0'/><GradientStop Color='#B09BFF' Offset='0.58'/><GradientStop Color='#EE9EC4' Offset='1'/></LinearGradientBrush>"
                : (danger ? "<SolidColorBrush Color='#2A162E'/>" : "<SolidColorBrush Color='#17223E'/>");
            string bgHover = primary
                ? "<LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#95BCFF' Offset='0'/><GradientStop Color='#C4B2FF' Offset='0.58'/><GradientStop Color='#F5B4D4' Offset='1'/></LinearGradientBrush>"
                : (danger ? "<SolidColorBrush Color='#421F3B'/>" : "<SolidColorBrush Color='#22335C'/>");
            string border = primary ? "#C8DCFF" : (danger ? "#7B3A5C" : "#445E96");
            string fg = primary ? "#090E1C" : (danger ? "#FFDCEB" : "#ECF2FF");

            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='Bd' CornerRadius='11' BorderThickness='1' BorderBrush='" + border + "' Padding='{TemplateBinding Padding}' RenderTransformOrigin='0.5,0.5'>" +
                "<Border.RenderTransform><ScaleTransform x:Name='Sc' ScaleX='1' ScaleY='1'/></Border.RenderTransform>" +
                "<Border.Background>" + bg + "</Border.Background>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='" + fg + "'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Bd' Property='Background'><Setter.Value>" + bgHover + "</Setter.Value></Setter>" +
                "</Trigger>" +
                "<Trigger Property='IsPressed' Value='True'>" +
                "<Trigger.EnterActions><BeginStoryboard><Storyboard>" +
                "<DoubleAnimation Storyboard.TargetName='Sc' Storyboard.TargetProperty='ScaleX' To='0.97' Duration='0:0:0.08'/>" +
                "<DoubleAnimation Storyboard.TargetName='Sc' Storyboard.TargetProperty='ScaleY' To='0.97' Duration='0:0:0.08'/>" +
                "</Storyboard></BeginStoryboard></Trigger.EnterActions>" +
                "<Trigger.ExitActions><BeginStoryboard><Storyboard>" +
                "<DoubleAnimation Storyboard.TargetName='Sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='0:0:0.12'/>" +
                "<DoubleAnimation Storyboard.TargetName='Sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='0:0:0.12'/>" +
                "</Storyboard></BeginStoryboard></Trigger.ExitActions>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bd' Property='Opacity' Value='0.42'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static ControlTemplate RoundedTextBoxTemplate()
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>" +
                "<Border x:Name='Bd' CornerRadius='9' Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ScrollViewer x:Name='PART_ContentHost' Margin='0' VerticalAlignment='Center'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Bd' Property='BorderBrush' Value='#84ADFF'/></Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bd' Property='Opacity' Value='0.5'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static ControlTemplate GhostButtonTemplate(string hoverHex, int radius)
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='Bd' CornerRadius='" + radius + "' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='" + hoverHex + "'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        public static System.Windows.Shapes.Path VectorIcon(string data, double size, SolidColorBrush stroke, double thickness)
        {
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = stroke;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.VerticalAlignment = VerticalAlignment.Center;
            p.HorizontalAlignment = HorizontalAlignment.Center;
            return p;
        }
    }

    public static class CoreEngine
    {
        public static string FindAntigravityRoot()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] roots = new string[]
            {
                System.IO.Path.Combine(local, "Programs", "antigravity"),
                System.IO.Path.Combine(local, "Programs", "Antigravity"),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity")
            };
            for (int i = 0; i < roots.Length; i++)
            {
                if (File.Exists(System.IO.Path.Combine(roots[i], "Antigravity.exe"))) return roots[i];
            }
            return null;
        }

        public static string ReadAsarVersion(string hostRoot)
        {
            if (string.IsNullOrEmpty(hostRoot)) return null;
            string asar = System.IO.Path.Combine(hostRoot, "resources", "app.asar");
            if (!File.Exists(asar)) return null;
            try
            {
                using (FileStream fs = new FileStream(asar, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    uint p0 = br.ReadUInt32();
                    if (p0 != 4) return null;
                    uint headerTotal = br.ReadUInt32();
                    br.ReadUInt32();
                    uint jsonLen = br.ReadUInt32();
                    if (jsonLen > 16 * 1024 * 1024) return null;
                    string headerJson = Encoding.UTF8.GetString(br.ReadBytes((int)jsonLen));
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 32 * 1024 * 1024;
                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(headerJson);
                    Dictionary<string, object> files = root["files"] as Dictionary<string, object>;
                    Dictionary<string, object> pkg = files["package.json"] as Dictionary<string, object>;
                    long offset = Convert.ToInt64(pkg["offset"]);
                    int size = Convert.ToInt32(pkg["size"]);
                    fs.Seek(8 + headerTotal + offset, SeekOrigin.Begin);
                    string pkgJson = Encoding.UTF8.GetString(br.ReadBytes(size));
                    Dictionary<string, object> pkgObj = ser.Deserialize<Dictionary<string, object>>(pkgJson);
                    return pkgObj.ContainsKey("version") ? Convert.ToString(pkgObj["version"]) : null;
                }
            }
            catch { return null; }
        }

        public static string GetNodeVersion()
        {
            try
            {
                string stdout, stderr;
                int rc = RunProcess("node", "-v", null, out stdout, out stderr, null);
                if (rc == 0 && !string.IsNullOrWhiteSpace(stdout)) return stdout.Trim();
            }
            catch { }
            return null;
        }

        public static bool IsPortOpen(int port)
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(180);
                    if (!ok) return false;
                    c.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        public static void ExtractPayload(string targetDir, Action<string> log)
        {
            Directory.CreateDirectory(targetDir);
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(Program.PayloadResource))
            {
                if (stream == null) throw new InvalidOperationException("Embedded release payload not found.");
                using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    int count = 0;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        string rel = entry.FullName.Replace('\\', '/');
                        int slash = rel.IndexOf('/');
                        if (slash >= 0) rel = rel.Substring(slash + 1);
                        if (string.IsNullOrEmpty(rel)) continue;

                        string dest = System.IO.Path.Combine(targetDir, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
                        if (rel.EndsWith("/"))
                        {
                            Directory.CreateDirectory(dest);
                            continue;
                        }
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest));
                        using (Stream es = entry.Open())
                        using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            es.CopyTo(fs);
                        }
                        count++;
                    }
                    if (log != null) log("Extracted " + count + " files to " + targetDir);
                }
            }
        }

        public static void ApplyConfig(string installDir, AppOptions opts)
        {
            string cfgPath = System.IO.Path.Combine(installDir, "agarmor.config.json");
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> root = File.Exists(cfgPath)
                ? ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfgPath, Encoding.UTF8))
                : new Dictionary<string, object>();

            Dictionary<string, object> divert = EnsureSection(root, "divert");
            divert["port"] = opts.ProxyPort;
            divert["proxy"] = (opts.UpstreamProxy ?? "").Trim();

            Dictionary<string, object> badge = EnsureSection(root, "badge");
            badge["enabled"] = opts.ShowBadge;

            Dictionary<string, object> watermark = EnsureSection(root, "watermark");
            watermark["enabled"] = opts.DarkTheme;
            watermark["bg"] = opts.DarkTheme ? "#0b1020" : "";
            watermark["logo"] = false;
            watermark["font"] = opts.ComfortaaFont;
            watermark["rounded"] = opts.DarkTheme;
            if (!watermark.ContainsKey("logoOpacity")) watermark["logoOpacity"] = 0.08;

            Dictionary<string, object> steps = EnsureSection(root, "steps");
            steps["disableNative"] = opts.SafeStepsAnalogue;
            steps["analogue"] = opts.SafeStepsAnalogue;

            Dictionary<string, object> freeze = EnsureSection(root, "freeze");
            freeze["enabled"] = opts.FreezeUpdates;

            string json = PrettyJson(ser.Serialize(root));
            File.WriteAllText(cfgPath, json, new UTF8Encoding(false));
        }

        public static int ReadProxyPort(string installDir, int fallbackPort)
        {
            try
            {
                string cfgPath = System.IO.Path.Combine(installDir, "agarmor.config.json");
                if (!File.Exists(cfgPath)) return fallbackPort;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfgPath, Encoding.UTF8));
                if (root != null && root.ContainsKey("divert") && root["divert"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> d = (Dictionary<string, object>)root["divert"];
                    if (d.ContainsKey("port") && d["port"] != null)
                    {
                        int p;
                        if (int.TryParse(d["port"].ToString(), out p) && p > 0 && p <= 65535) return p;
                    }
                }
            }
            catch { }
            return fallbackPort;
        }

        private static Dictionary<string, object> EnsureSection(Dictionary<string, object> root, string key)
        {
            if (root.ContainsKey(key) && root[key] is Dictionary<string, object>) return (Dictionary<string, object>)root[key];
            Dictionary<string, object> d = new Dictionary<string, object>();
            root[key] = d;
            return d;
        }

        private static string PrettyJson(string raw)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0;
            bool inStr = false;
            bool esc = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (inStr)
                {
                    sb.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; sb.Append(c); }
                else if (c == '{' || c == '[') { sb.Append(c); sb.Append('\n'); indent++; sb.Append(' ', indent * 2); }
                else if (c == '}' || c == ']') { sb.Append('\n'); indent = Math.Max(0, indent - 1); sb.Append(' ', indent * 2); sb.Append(c); }
                else if (c == ',') { sb.Append(c); sb.Append('\n'); sb.Append(' ', indent * 2); }
                else if (c == ':') { sb.Append(": "); }
                else if (!char.IsWhiteSpace(c)) { sb.Append(c); }
            }
            sb.Append('\n');
            return sb.ToString();
        }

        public static void ConfigureStartupShortcut(string installDir, bool enabled, Action<string> log)
        {
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            string lnk = System.IO.Path.Combine(startup, "AgArmor-Proxy.lnk");
            string legacyLnk = System.IO.Path.Combine(startup, "Antigravity-Armor-Proxy.lnk");
            try { if (File.Exists(legacyLnk)) File.Delete(legacyLnk); } catch { }

            if (!enabled)
            {
                try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }
                if (log != null) log("Autostart shortcut disabled.");
                return;
            }

            string vbs = System.IO.Path.Combine(installDir, "scripts", "win", "start-proxy-hidden.vbs");
            if (!File.Exists(vbs)) { if (log != null) log("start-proxy-hidden.vbs not found."); return; }

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { "wscript.exe" });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { "\"" + vbs + "\"" });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { installDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "AgArmor silent local proxy" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                if (log != null) log("Registered silent proxy autostart: " + lnk);
            }
            finally
            {
                try { System.Runtime.InteropServices.Marshal.ReleaseComObject(shell); } catch { }
            }
        }

        public static void StopAntigravityProcesses(Action<string> log)
        {
            string[] names = new string[] { "Antigravity", "language_server" };
            int killed = 0;
            for (int n = 0; n < names.Length; n++)
            {
                Process[] procs = Process.GetProcessesByName(names[n]);
                for (int i = 0; i < procs.Length; i++)
                {
                    try { procs[i].Kill(); procs[i].WaitForExit(3000); killed++; } catch { }
                    finally { procs[i].Dispose(); }
                }
            }
            if (killed > 0)
            {
                if (log != null) log("Stopped " + killed + " running Antigravity process(es).");
                Thread.Sleep(1000);
            }
        }

        public static int RunProcess(string fileName, string args, string workDir, out string stdout, out string stderr, Action<string> onLine)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = args;
            if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir)) psi.WorkingDirectory = workDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            StringBuilder outBuf = new StringBuilder();
            StringBuilder errBuf = new StringBuilder();

            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (outBuf) { outBuf.AppendLine(e.Data); }
                    if (onLine != null) onLine(e.Data);
                };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (errBuf) { errBuf.AppendLine(e.Data); }
                    if (onLine != null) onLine("[stderr] " + e.Data);
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                stdout = outBuf.ToString();
                stderr = errBuf.ToString();
                return p.ExitCode;
            }
        }

        public static string EnsureAgPatchExe(string installDir)
        {
            string baseDir = (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
                ? System.IO.Path.Combine(installDir, "tools")
                : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AgArmor");
            Directory.CreateDirectory(baseDir);
            string dest = System.IO.Path.Combine(baseDir, "agpatch.exe");
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(Program.AgPatchResource))
            {
                if (stream == null) throw new InvalidOperationException("Embedded agpatch.exe not found.");
                bool needWrite = !File.Exists(dest);
                if (!needWrite)
                {
                    try { needWrite = (new FileInfo(dest).Length != stream.Length); } catch { needWrite = true; }
                }
                if (needWrite)
                {
                    using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.CopyTo(fs);
                    }
                }
            }
            return dest;
        }

        private static string DictStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
            return "";
        }

        private static int DictInt(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { }
            }
            return 0;
        }

        private static bool DictBool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); } catch { }
            }
            return false;
        }

        private static double DictDouble(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return 0.0;
        }

        public static AgPatchRunSummary ParseAgPatchJson(string stdout)
        {
            AgPatchRunSummary sum = new AgPatchRunSummary();
            if (string.IsNullOrEmpty(stdout)) return sum;
            string trimmed = stdout.Trim();
            int start = trimmed.IndexOf('{');
            int end = trimmed.LastIndexOf('}');
            if (start < 0 || end <= start) return sum;
            string json = trimmed.Substring(start, end - start + 1);
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return sum;
                sum.Parsed = true;
                sum.Version = DictStr(root, "version");
                sum.ExitCode = DictInt(root, "exitCode");
                sum.ElapsedMs = DictDouble(root, "elapsedMs");
                object tObj;
                if (root.TryGetValue("targets", out tObj))
                {
                    IList list = tObj as IList;
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            Dictionary<string, object> td = list[i] as Dictionary<string, object>;
                            if (td == null) continue;
                            AgPatchTargetInfo ti = new AgPatchTargetInfo();
                            ti.Kind = DictStr(td, "targetKind");
                            ti.Path = DictStr(td, "path");
                            ti.Exists = DictBool(td, "exists");
                            ti.Engine = DictStr(td, "engine");
                            ti.Status = DictStr(td, "status");
                            ti.Message = DictStr(td, "message");
                            ti.StockCount = DictInt(td, "stockCount");
                            ti.PatchedCount = DictInt(td, "patchedCount");
                            ti.ExitCode = DictInt(td, "exitCode");
                            ti.BackupCreated = DictBool(td, "backupCreated");
                            ti.BackupPath = DictStr(td, "backupPath");
                            ti.ScanMs = DictDouble(td, "scanMs");
                            object bkObj;
                            if (td.TryGetValue("backups", out bkObj))
                            {
                                IList bkList = bkObj as IList;
                                if (bkList != null) ti.BackupCount = bkList.Count;
                            }
                            sum.Targets.Add(ti);
                        }
                    }
                }
            }
            catch { }
            return sum;
        }

        public static AgPatchRunSummary QueryAgPatchStatus(string installDir)
        {
            try
            {
                string exe = EnsureAgPatchExe(installDir);
                string o, e;
                RunProcess(exe, "--all --status --json", System.IO.Path.GetDirectoryName(exe), out o, out e, null);
                return ParseAgPatchJson(o);
            }
            catch
            {
                return new AgPatchRunSummary();
            }
        }
    }

    public class AgPatchTargetInfo
    {
        public string Kind;
        public string Path;
        public bool Exists;
        public string Engine;
        public string Status;
        public string Message;
        public int StockCount;
        public int PatchedCount;
        public int ExitCode;
        public bool BackupCreated;
        public string BackupPath;
        public double ScanMs;
        public int BackupCount;
    }

    public class AgPatchRunSummary
    {
        public bool Parsed;
        public string Version;
        public int ExitCode;
        public double ElapsedMs;
        public List<AgPatchTargetInfo> Targets = new List<AgPatchTargetInfo>();
    }

    public class MainWindow : Window
    {
        private bool _ru;
        private bool _busy;
        private readonly bool _previewMode;
        private int _activeTab; // 0 = Controls, 1 = Activity
        private bool _netExpanded;
        private bool _rawLogVisible;

        private TextBlock _lblSubtitle;
        private TextBlock _lblStatusIdeTitle, _lblStatusNodeTitle, _lblStatusProxyTitle, _lblStatusAgPatchTitle;
        private TextBlock _lblStatusIdeVal, _lblStatusNodeVal, _lblStatusProxyVal, _lblStatusAgPatchVal;
        private Ellipse _dotIde, _dotNode, _dotProxy, _dotAgPatch;
        private Button _btnAgPatch, _btnAgPatchRestore;
        private TextBlock _lblAgPatchBtn;

        private Button _tabCtrlBtn, _tabLogBtn, _langBtn;
        private Grid _ctrlPanel, _logPanel;

        private TextBlock _lblPathHeader;
        private TextBox _txtPath;
        private Button _btnBrowse;

        private TextBlock _lblOptionsHeader;
        private CheckBox _chkAutostart, _chkFreeze, _chkBadge, _chkDarkTheme, _chkComfortaaFont, _chkSafeSteps, _chkProxyOnly, _chkLaunch;
        private TextBlock[] _optTitles = new TextBlock[8];
        private TextBlock[] _optDescs = new TextBlock[8];
        private Border[] _optHintBoxes = new Border[8];
        private bool[] _optHintOpen = new bool[8];
        private Button[] _optHintBtns = new Button[8];

        private TextBlock _lblNetHeader, _lblNetSummary;
        private System.Windows.Shapes.Path _netChevron;
        private RotateTransform _netChevronRot;
        private Border _netDrawer;
        private TextBlock _lblPort, _lblUpstream;
        private TextBox _txtPort, _txtUpstream;

        private ScrollViewer _feedScroll;
        private StackPanel _feedStack;
        private TextBlock _feedEmptyHint;
        private Border _rawLogCard;
        private TextBox _rawLogBox;
        private Button _btnToggleRaw, _btnCopyLog, _btnOpenDir;
        private StringBuilder _rawLogBuffer = new StringBuilder();
        private StringBuilder _humanLogBuffer = new StringBuilder();

        private Border _progressTrack, _progressFill;
        private TextBlock _lblFooterStatus;
        private Button _btnInstall, _btnVerify, _btnRestartProxy, _btnUninstall;

        public MainWindow(bool russian, bool previewMode, int startTab, int expandHint)
        {
            _ru = russian;
            _previewMode = previewMode;

            Title = "AgArmor";
            Width = 916;
            Height = 724;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Foreground = Theme.TextPrimary;
            ResizeMode = ResizeMode.CanMinimize;
            FontFamily = Theme.UiFont;
            Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Theme.DarkScrollBarStyle());

            Content = BuildUi();
            ApplyLocale();
            SwitchTab(startTab, false);

            if (expandHint >= 0 && expandHint < 8)
            {
                ToggleHint(expandHint, false);
            }

            if (!previewMode)
            {
                Opacity = 0;
                Loaded += delegate
                {
                    DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
                    fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                    BeginAnimation(Window.OpacityProperty, fade);
                    RefreshEnvironmentAsync();
                };
            }
            else
            {
                SetChip(_dotIde, _lblStatusIdeVal, Theme.StatusOk, "v2.39.0");
                SetChip(_dotNode, _lblStatusNodeVal, Theme.StatusOk, "v26.14.0");
                SetChip(_dotProxy, _lblStatusProxyVal, Theme.StatusOk, _ru ? ":50100 Активен" : ":50100 Active");
                SetChip(_dotAgPatch, _lblStatusAgPatchVal, Theme.StatusOk, "IDE 2/2 · CLI 5/5");
                if (startTab == 1) PopulatePreviewActivity();
            }
        }

        private void PopulatePreviewActivity()
        {
            ClearJournal();
            AddJournalEntry("ok", _ru ? "Node.js готов" : "Node.js ready", _ru ? "Обнаружена среда Node.js v26.14.0" : "Detected Node.js v26.14.0", false);
            AddJournalEntry("ok", _ru ? "Antigravity найден" : "Antigravity detected", _ru ? "Установлена версия v2.38.0, профиль совместим" : "Found v2.38.0 with matching profile", false);
            AddJournalEntry("ok", _ru ? "Слои и тема применены" : "Layers & theme applied", _ru ? "Файлы обновлены, резервные копии сохранены" : "Patches applied cleanly with backups", false);
            AddJournalEntry("ok", _ru ? "Локальный прокси запущен" : "Local proxy running", _ru ? "Порт 50100 активен, тихий автозапуск включён" : "Port 50100 active, silent autostart enabled", false);
            AddJournalEntry("ok", _ru ? "Готово к работе" : "All set", _ru ? "Откройте новый чат (+) в Antigravity" : "Open a new conversation (+) in Antigravity", false);
        }

        public void SchedulePreviewCapture(string pngPath)
        {
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -3000;
            Top = -3000;
            ContentRendered += delegate
            {
                try
                {
                    UpdateLayout();
                    double dpi = 144.0;
                    double scale = dpi / 96.0;
                    RenderTargetBitmap rtb = new RenderTargetBitmap(
                        (int)Math.Round(ActualWidth * scale),
                        (int)Math.Round(ActualHeight * scale),
                        dpi, dpi, PixelFormats.Pbgra32);
                    rtb.Render(this);

                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(pngPath)));
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(rtb));
                    using (FileStream fs = new FileStream(pngPath, FileMode.Create, FileAccess.Write))
                    {
                        enc.Save(fs);
                    }
                }
                finally
                {
                    Close();
                    Environment.Exit(0);
                }
            };
        }

        private UIElement BuildUi()
        {
            Grid shell = new Grid { Margin = new Thickness(16) };

            Border outer = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = Theme.WindowBackdropBrush(),
                BorderBrush = Theme.OuterBorderGradient(),
                BorderThickness = new Thickness(1.2),
                Effect = new DropShadowEffect
                {
                    Color = Theme.Hex("#02040A"),
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Opacity = 0.68
                }
            };

            Grid layered = new Grid { ClipToBounds = true };
            layered.SizeChanged += delegate
            {
                if (layered.ActualWidth > 2 && layered.ActualHeight > 2)
                {
                    layered.Clip = new RectangleGeometry(new Rect(0, 0, layered.ActualWidth, layered.ActualHeight), 19, 19);
                }
            };

            // Subtle ambient frosted orbs clipped smoothly inside the rounded window
            Canvas ambient = new Canvas { IsHitTestVisible = false };
            ambient.Children.Add(MakeOrb(-90, -110, 420, 56, 125, 166, 255));
            ambient.Children.Add(MakeOrb(540, 320, 380, 44, 242, 166, 200));
            ambient.Children.Add(MakeOrb(260, 40, 310, 36, 174, 154, 255));
            layered.Children.Add(ambient);

            Grid mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement left = BuildSidebar();
            Grid.SetColumn(left, 0);
            mainGrid.Children.Add(left);

            UIElement right = BuildRightPane();
            Grid.SetColumn(right, 1);
            mainGrid.Children.Add(right);

            layered.Children.Add(mainGrid);
            outer.Child = layered;
            shell.Children.Add(outer);
            return shell;
        }

        private Ellipse MakeOrb(double x, double y, double size, byte alpha, byte r, byte g, byte b)
        {
            Ellipse e = new Ellipse { Width = size, Height = size };
            RadialGradientBrush rg = new RadialGradientBrush();
            rg.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, r, g, b), 0.0));
            rg.GradientStops.Add(new GradientStop(Color.FromArgb(0, r, g, b), 1.0));
            rg.Freeze();
            e.Fill = rg;
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            return e;
        }

        private UIElement BuildSidebar()
        {
            Border side = new Border
            {
                Background = Theme.SidebarGradient(),
                BorderBrush = Theme.Brush("#2A93B7FF"),
                BorderThickness = new Thickness(0, 0, 1, 0)
            };
            side.MouseLeftButtonDown += OnDragMove;

            Grid g = new Grid { Margin = new Thickness(22, 24, 22, 18) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid hero = new Grid { Width = 168, Height = 152, HorizontalAlignment = HorizontalAlignment.Center };
            Ellipse halo = new Ellipse { Width = 148, Height = 148 };
            RadialGradientBrush rb = new RadialGradientBrush();
            rb.GradientStops.Add(new GradientStop(Color.FromArgb(88, 147, 183, 255), 0.0));
            rb.GradientStops.Add(new GradientStop(Color.FromArgb(40, 194, 180, 255), 0.55));
            rb.GradientStops.Add(new GradientStop(Color.FromArgb(0, 17, 25, 50), 1.0));
            halo.Fill = rb;
            hero.Children.Add(halo);

            hero.Children.Add(MakeSparkle(16, 20, 9, "#DCE8FF", 0.85));
            hero.Children.Add(MakeSparkle(142, 28, 7, "#F2A6C8", 0.90));
            hero.Children.Add(MakeSparkle(146, 116, 10, "#C2B4FF", 0.80));
            hero.Children.Add(MakeSparkle(12, 112, 6, "#F2A6C8", 0.78));

            Border ring = new Border
            {
                Width = 122,
                Height = 122,
                CornerRadius = new CornerRadius(61),
                Padding = new Thickness(3),
                Background = Theme.AccentGradient(),
                Effect = new DropShadowEffect { Color = Theme.Hex("#88ACFF"), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.42 }
            };
            Ellipse portrait = new Ellipse { Width = 116, Height = 116 };
            BitmapImage bmp = LoadAvatarBitmap();
            if (bmp != null)
            {
                ImageBrush ib = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(ib, BitmapScalingMode.HighQuality);
                portrait.Fill = ib;
            }
            else portrait.Fill = Theme.BgCard;
            ring.Child = portrait;
            hero.Children.Add(ring);
            Grid.SetRow(hero, 0);
            g.Children.Add(hero);

            StackPanel titleBox = new StackPanel { Margin = new Thickness(0, 8, 0, 18), HorizontalAlignment = HorizontalAlignment.Center };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = "AgArmor",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary
            });
            titleRow.Children.Add(new Border
            {
                Background = Theme.Brush("#1C2847"),
                BorderBrush = Theme.Brush("#445E99"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "v" + Program.AppVersion, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.AccentIce }
            });
            titleBox.Children.Add(titleRow);

            _lblSubtitle = new TextBlock
            {
                FontSize = 11.5,
                Foreground = Theme.TextSecondary,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            titleBox.Children.Add(_lblSubtitle);
            Grid.SetRow(titleBox, 1);
            g.Children.Add(titleBox);

            StackPanel chips = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            chips.Children.Add(MakeStatusCard(out _dotIde, out _lblStatusIdeTitle, out _lblStatusIdeVal));
            chips.Children.Add(MakeStatusCard(out _dotNode, out _lblStatusNodeTitle, out _lblStatusNodeVal));
            chips.Children.Add(MakeStatusCard(out _dotProxy, out _lblStatusProxyTitle, out _lblStatusProxyVal));
            chips.Children.Add(MakeStatusCard(out _dotAgPatch, out _lblStatusAgPatchTitle, out _lblStatusAgPatchVal));

            Grid agRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            agRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            agRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            agRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

            StackPanel agBtnContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Shapes.Path agIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,1 L 11,3.2 V 6.8 C 11,9.6 8.9,11.6 6,12.6 C 3.1,11.6 1,9.6 1,6.8 V 3.2 Z"),
                Stroke = Theme.AccentIce,
                StrokeThickness = 1.4,
                Fill = Theme.Brush("#337DA6FF"),
                Width = 12,
                Height = 13,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _lblAgPatchBtn = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            agBtnContent.Children.Add(agIcon);
            agBtnContent.Children.Add(_lblAgPatchBtn);

            _btnAgPatch = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 9, 10, 9),
                Content = agBtnContent
            };
            _btnAgPatch.Click += delegate { StartAgPatchAction(); };

            System.Windows.Shapes.Path undoIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 3,6 A 4.5,4.5 0 1 1 4.2,9.2 M 3,2.5 V 6 H 6.5"),
                Stroke = Theme.Brush("#FFDCEB"),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnAgPatchRestore = new Button
            {
                Template = Theme.PillButtonTemplate("danger"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(6, 9, 6, 9),
                Content = undoIcon
            };
            _btnAgPatchRestore.Click += delegate { StartAgPatchRestoreAction(); };

            Grid.SetColumn(_btnAgPatch, 0);
            Grid.SetColumn(_btnAgPatchRestore, 2);
            agRow.Children.Add(_btnAgPatch);
            agRow.Children.Add(_btnAgPatchRestore);
            chips.Children.Add(agRow);

            Grid.SetRow(chips, 2);
            g.Children.Add(chips);

            Button linkBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = Theme.GhostButtonTemplate("#1B2746", 9),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 6, 10, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                Content = new TextBlock { Text = "github.com/BlackPure/AgArmor", FontSize = 10.5, Foreground = Theme.TextMuted }
            };
            linkBtn.Click += delegate { try { Process.Start(new ProcessStartInfo(Program.RepoUrl) { UseShellExecute = true }); } catch { } };
            Grid.SetRow(linkBtn, 3);
            g.Children.Add(linkBtn);

            side.Child = g;
            return side;
        }

        private UIElement MakeSparkle(double x, double y, double size, string hex, double opacity)
        {
            System.Windows.Shapes.Path star = new System.Windows.Shapes.Path();
            star.Data = Geometry.Parse("M 0,-1 L 0.25,-0.25 L 1,0 L 0.25,0.25 L 0,1 L -0.25,0.25 L -1,0 L -0.25,-0.25 Z");
            star.Fill = Theme.Brush(hex);
            star.Opacity = opacity;
            star.Width = size;
            star.Height = size;
            star.Stretch = Stretch.Fill;
            star.HorizontalAlignment = HorizontalAlignment.Left;
            star.VerticalAlignment = VerticalAlignment.Top;
            star.Margin = new Thickness(x, y, 0, 0);
            return star;
        }

        private Border MakeStatusCard(out Ellipse dot, out TextBlock title, out TextBlock val)
        {
            Border b = new Border
            {
                Background = Theme.Brush("#A8101930"),
                BorderBrush = Theme.GlassBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 9)
            };
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            dot = new Ellipse { Width = 8, Height = 8, Fill = Theme.StatusIdle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
            title = new TextBlock { FontSize = 11, Foreground = Theme.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            val = new TextBlock { Text = "...", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 0);
            Grid.SetColumn(title, 1);
            Grid.SetColumn(val, 2);
            row.Children.Add(dot);
            row.Children.Add(title);
            row.Children.Add(val);
            b.Child = row;
            return b;
        }

        private UIElement BuildRightPane()
        {
            Grid right = new Grid { Margin = new Thickness(22, 16, 22, 18) };
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top bar (draggable)
            Grid topBar = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 14) };
            topBar.MouseLeftButtonDown += OnDragMove;
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border tabShell = new Border
            {
                Background = Theme.Brush("#A8121B34"),
                BorderBrush = Theme.BorderSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(3)
            };
            StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
            _tabCtrlBtn = MakeTabButton(0);
            _tabLogBtn = MakeTabButton(1);
            tabs.Children.Add(_tabCtrlBtn);
            tabs.Children.Add(_tabLogBtn);
            tabShell.Child = tabs;
            Grid.SetColumn(tabShell, 0);
            topBar.Children.Add(tabShell);

            StackPanel winCtrls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _langBtn = new Button
            {
                Background = Theme.Brush("#15203A"),
                BorderBrush = Theme.Brush("#344D7F"),
                BorderThickness = new Thickness(1),
                Template = Theme.GhostButtonTemplate("#223258", 9),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 8, 0),
                Content = new TextBlock { Text = "EN | RU", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.AccentIce }
            };
            _langBtn.Click += delegate { _ru = !_ru; ApplyLocale(); };

            Button minBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = Theme.GhostButtonTemplate("#1E2945", 8),
                Cursor = Cursors.Hand,
                Width = 30,
                Height = 28,
                Margin = new Thickness(0, 0, 4, 0),
                Content = Theme.VectorIcon("M 0,0 L 10,0", 10, Theme.TextSecondary, 1.6)
            };
            minBtn.Click += delegate { WindowState = WindowState.Minimized; };

            Button closeBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Template = Theme.GhostButtonTemplate("#7F1D3A", 8),
                Cursor = Cursors.Hand,
                Width = 30,
                Height = 28,
                Content = Theme.VectorIcon("M 0,0 L 9,9 M 9,0 L 0,9", 9, Theme.TextPrimary, 1.6)
            };
            closeBtn.Click += delegate { Close(); };

            winCtrls.Children.Add(_langBtn);
            winCtrls.Children.Add(minBtn);
            winCtrls.Children.Add(closeBtn);
            Grid.SetColumn(winCtrls, 2);
            topBar.Children.Add(winCtrls);

            Grid.SetRow(topBar, 0);
            right.Children.Add(topBar);

            Grid body = new Grid();
            _ctrlPanel = BuildControlsTab();
            _logPanel = BuildJournalTab();
            body.Children.Add(_ctrlPanel);
            body.Children.Add(_logPanel);
            Grid.SetRow(body, 1);
            right.Children.Add(body);

            UIElement dock = BuildBottomDock();
            Grid.SetRow(dock, 2);
            right.Children.Add(dock);

            return right;
        }

        private Button MakeTabButton(int index)
        {
            Button b = new Button
            {
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 6, 16, 6),
                Template = Theme.GhostButtonTemplate("#1D2845", 8),
                Content = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextSecondary }
            };
            b.Click += delegate { SwitchTab(index, true); };
            return b;
        }

        private Grid BuildControlsTab()
        {
            Grid g = new Grid { RenderTransform = new TranslateTransform(0, 0) };
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel stack = new StackPanel();

            // 1. Directory card
            Border pathCard = MakeCard();
            StackPanel pc = new StackPanel();
            _lblPathHeader = MakeSectionLabel();
            pc.Children.Add(_lblPathHeader);

            Grid pathRow = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtPath = MakeTextBox(@"C:\Tools\AgArmor");
            _btnBrowse = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(8, 0, 0, 0),
                Content = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary }
            };
            _btnBrowse.Click += OnBrowseFolder;

            Grid.SetColumn(_txtPath, 0);
            Grid.SetColumn(_btnBrowse, 1);
            pathRow.Children.Add(_txtPath);
            pathRow.Children.Add(_btnBrowse);
            pc.Children.Add(pathRow);
            pathCard.Child = pc;
            stack.Children.Add(pathCard);

            // 2. Clean options card with collapsible (?) hints
            Border optCard = MakeCard();
            StackPanel oc = new StackPanel();
            _lblOptionsHeader = MakeSectionLabel();
            _lblOptionsHeader.Margin = new Thickness(0, 0, 0, 4);
            oc.Children.Add(_lblOptionsHeader);

            _chkAutostart = AddOptionRow(oc, 0, true);
            _chkFreeze = AddOptionRow(oc, 1, true);
            _chkBadge = AddOptionRow(oc, 2, true);
            _chkDarkTheme = AddOptionRow(oc, 3, true);
            _chkComfortaaFont = AddOptionRow(oc, 4, true);
            _chkSafeSteps = AddOptionRow(oc, 5, true);
            _chkProxyOnly = AddOptionRow(oc, 6, false);
            _chkLaunch = AddOptionRow(oc, 7, true);

            optCard.Child = oc;
            stack.Children.Add(optCard);

            // 3. Collapsible Network & Proxy drawer (clean by default)
            Border netCard = MakeCard();
            netCard.Margin = new Thickness(0, 0, 0, 2);
            StackPanel nc = new StackPanel();

            Grid netHead = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            netHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            netHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            netHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _lblNetHeader = MakeSectionLabel();
            _lblNetHeader.VerticalAlignment = VerticalAlignment.Center;
            _lblNetSummary = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            _netChevronRot = new RotateTransform(0);
            _netChevron = Theme.VectorIcon("M 0,0 L 5,5 L 0,10", 9, Theme.TextSecondary, 1.8);
            _netChevron.RenderTransformOrigin = new Point(0.5, 0.5);
            _netChevron.RenderTransform = _netChevronRot;

            Grid.SetColumn(_lblNetHeader, 0);
            Grid.SetColumn(_lblNetSummary, 1);
            Grid.SetColumn(_netChevron, 2);
            netHead.Children.Add(_lblNetHeader);
            netHead.Children.Add(_lblNetSummary);
            netHead.Children.Add(_netChevron);
            netHead.MouseLeftButtonUp += delegate { ToggleNetworkDrawer(true); };
            nc.Children.Add(netHead);

            _netDrawer = new Border
            {
                MaxHeight = 0,
                Opacity = 0,
                ClipToBounds = true,
                Margin = new Thickness(0)
            };
            Grid netRow = new Grid { Margin = new Thickness(0, 10, 0, 2) };
            netRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            netRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            netRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel pCol = new StackPanel();
            _lblPort = new TextBlock { FontSize = 11, Foreground = Theme.TextMuted, Margin = new Thickness(0, 0, 0, 4) };
            _txtPort = MakeTextBox("50100");
            _txtPort.TextChanged += delegate { UpdateNetSummary(); };
            pCol.Children.Add(_lblPort);
            pCol.Children.Add(_txtPort);
            Grid.SetColumn(pCol, 0);
            netRow.Children.Add(pCol);

            StackPanel uCol = new StackPanel();
            _lblUpstream = new TextBlock { FontSize = 11, Foreground = Theme.TextMuted, Margin = new Thickness(0, 0, 0, 4) };
            _txtUpstream = MakeTextBox("");
            uCol.Children.Add(_lblUpstream);
            uCol.Children.Add(_txtUpstream);
            Grid.SetColumn(uCol, 2);
            netRow.Children.Add(uCol);

            _netDrawer.Child = netRow;
            nc.Children.Add(_netDrawer);
            netCard.Child = nc;
            stack.Children.Add(netCard);

            sv.Content = stack;
            g.Children.Add(sv);
            return g;
        }

        private CheckBox AddOptionRow(StackPanel parent, int idx, bool defaultOn)
        {
            StackPanel container = new StackPanel { Margin = new Thickness(0, idx == 0 ? 4 : 6, 0, 0) };

            Grid row = new Grid { MinHeight = 30 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _optTitles[idx] = new TextBlock
            {
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            int captured = idx;
            _optTitles[idx].MouseLeftButtonUp += delegate { ToggleHint(captured, true); };

            Button infoBtn = new Button
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Background = Theme.Brush("#182544"),
                BorderBrush = Theme.Brush("#395285"),
                BorderThickness = new Thickness(1),
                Template = Theme.GhostButtonTemplate("#283B69", 10),
                Content = new TextBlock
                {
                    Text = "?",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Theme.AccentIce,
                    Margin = new Thickness(0, 0, 0, 0.5)
                }
            };
            infoBtn.Click += delegate { ToggleHint(captured, true); };
            _optHintBtns[idx] = infoBtn;

            CheckBox cb = new CheckBox
            {
                IsChecked = defaultOn,
                Template = Theme.ToggleBaseTemplate(),
                VerticalAlignment = VerticalAlignment.Center
            };
            cb.Loaded += delegate { SyncToggleVisual(cb, false); };
            cb.Checked += delegate { SyncToggleVisual(cb, true); };
            cb.Unchecked += delegate { SyncToggleVisual(cb, true); };

            Grid.SetColumn(_optTitles[idx], 0);
            Grid.SetColumn(infoBtn, 1);
            Grid.SetColumn(cb, 3);
            row.Children.Add(_optTitles[idx]);
            row.Children.Add(infoBtn);
            row.Children.Add(cb);
            container.Children.Add(row);

            Border hintBox = new Border
            {
                MaxHeight = 0,
                Opacity = 0,
                ClipToBounds = true,
                Background = Theme.Brush("#101930"),
                BorderBrush = Theme.Brush("#2B4170"),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0)
            };
            _optDescs[idx] = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 6)
            };
            hintBox.Child = _optDescs[idx];
            _optHintBoxes[idx] = hintBox;
            container.Children.Add(hintBox);

            parent.Children.Add(container);
            return cb;
        }

        private void SyncToggleVisual(CheckBox cb, bool animate)
        {
            if (cb == null || cb.Template == null) return;
            Border trackOn = cb.Template.FindName("TrackOn", cb) as Border;
            Ellipse knob = cb.Template.FindName("Knob", cb) as Ellipse;
            if (trackOn == null || knob == null) return;
            TranslateTransform tt = knob.RenderTransform as TranslateTransform;
            if (tt == null) { tt = new TranslateTransform(0, 0); knob.RenderTransform = tt; }
            bool on = cb.IsChecked == true;
            double targetX = on ? 20.0 : 0.0;
            double targetOp = on ? 1.0 : 0.0;
            knob.Fill = on ? Brushes.White : Theme.Brush("#C8D8F8");
            if (!animate || _previewMode)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                trackOn.BeginAnimation(UIElement.OpacityProperty, null);
                tt.X = targetX;
                trackOn.Opacity = targetOp;
                return;
            }
            Duration dur = TimeSpan.FromMilliseconds(180);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, dur) { EasingFunction = ease });
            trackOn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, dur) { EasingFunction = ease });
        }

        private void ToggleHint(int idx, bool animate)
        {
            bool open = !_optHintOpen[idx];
            _optHintOpen[idx] = open;
            Border box = _optHintBoxes[idx];
            box.BorderThickness = open ? new Thickness(1) : new Thickness(0);
            box.Margin = open ? new Thickness(0, 5, 0, 2) : new Thickness(0);
            _optHintBtns[idx].Background = open ? Theme.Brush("#2A4073") : Theme.Brush("#182544");

            if (!animate)
            {
                box.MaxHeight = open ? 64 : 0;
                box.Opacity = open ? 1 : 0;
                return;
            }
            Duration dur = TimeSpan.FromMilliseconds(200);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            box.BeginAnimation(FrameworkElement.MaxHeightProperty, new DoubleAnimation(open ? 64 : 0, dur) { EasingFunction = ease });
            box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(open ? 1 : 0, dur) { EasingFunction = ease });
        }

        private void ToggleNetworkDrawer(bool animate)
        {
            _netExpanded = !_netExpanded;
            if (!animate)
            {
                _netDrawer.MaxHeight = _netExpanded ? 80 : 0;
                _netDrawer.Opacity = _netExpanded ? 1 : 0;
                _netChevronRot.Angle = _netExpanded ? 90 : 0;
                return;
            }
            Duration dur = TimeSpan.FromMilliseconds(210);
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _netDrawer.BeginAnimation(FrameworkElement.MaxHeightProperty, new DoubleAnimation(_netExpanded ? 80 : 0, dur) { EasingFunction = ease });
            _netDrawer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(_netExpanded ? 1 : 0, dur) { EasingFunction = ease });
            _netChevronRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(_netExpanded ? 90 : 0, dur) { EasingFunction = ease });
        }

        private void UpdateNetSummary()
        {
            if (_lblNetSummary == null) return;
            string p = (_txtPort != null && !string.IsNullOrWhiteSpace(_txtPort.Text)) ? _txtPort.Text.Trim() : "50100";
            _lblNetSummary.Text = ":" + p;
        }

        private Grid BuildJournalTab()
        {
            Grid g = new Grid { RenderTransform = new TranslateTransform(0, 0) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid viewHost = new Grid();

            // Human-friendly step feed
            Border feedCard = MakeCard();
            feedCard.Margin = new Thickness(0);
            feedCard.Padding = new Thickness(12, 10, 12, 10);
            Grid feedInner = new Grid();

            _feedScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _feedStack = new StackPanel();
            _feedScroll.Content = _feedStack;

            _feedEmptyHint = new TextBlock
            {
                FontSize = 12,
                Foreground = Theme.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(24)
            };

            feedInner.Children.Add(_feedScroll);
            feedInner.Children.Add(_feedEmptyHint);
            feedCard.Child = feedInner;
            viewHost.Children.Add(feedCard);

            // Optional raw developer log (hidden by default)
            _rawLogCard = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = Theme.BgTerminal,
                BorderBrush = Theme.BorderSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10)
            };
            _rawLogBox = new TextBox
            {
                IsReadOnly = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Theme.Brush("#D5E2FF"),
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                AcceptsReturn = true
            };
            _rawLogCard.Child = _rawLogBox;
            viewHost.Children.Add(_rawLogCard);

            Grid.SetRow(viewHost, 0);
            g.Children.Add(viewHost);

            // Journal toolbar
            Grid tools = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnToggleRaw = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(12, 6, 12, 6),
                Content = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextSecondary }
            };
            _btnToggleRaw.Click += delegate
            {
                _rawLogVisible = !_rawLogVisible;
                _rawLogCard.Visibility = _rawLogVisible ? Visibility.Visible : Visibility.Collapsed;
                UpdateRawToggleLabel();
            };

            StackPanel rightTools = new StackPanel { Orientation = Orientation.Horizontal };
            _btnCopyLog = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Content = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary }
            };
            _btnCopyLog.Click += delegate
            {
                try
                {
                    string txt = _rawLogVisible ? _rawLogBuffer.ToString() : (_humanLogBuffer.Length > 0 ? _humanLogBuffer.ToString() : _rawLogBuffer.ToString());
                    Clipboard.SetText(txt ?? "");
                    SetStatus(_ru ? "Журнал скопирован в буфер обмена." : "Activity copied to clipboard.");
                }
                catch { }
            };

            _btnOpenDir = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(12, 6, 12, 6),
                Content = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary }
            };
            _btnOpenDir.Click += delegate
            {
                string d = (_txtPath.Text ?? "").Trim();
                if (Directory.Exists(d))
                {
                    try { Process.Start(new ProcessStartInfo("explorer.exe", d) { UseShellExecute = true }); } catch { }
                }
            };

            rightTools.Children.Add(_btnCopyLog);
            rightTools.Children.Add(_btnOpenDir);
            Grid.SetColumn(_btnToggleRaw, 0);
            Grid.SetColumn(rightTools, 2);
            tools.Children.Add(_btnToggleRaw);
            tools.Children.Add(rightTools);
            Grid.SetRow(tools, 1);
            g.Children.Add(tools);
            return g;
        }

        private void UpdateRawToggleLabel()
        {
            if (_btnToggleRaw == null) return;
            TextBlock tb = (TextBlock)_btnToggleRaw.Content;
            if (_ru) tb.Text = _rawLogVisible ? "Понятный журнал" : "Тех. лог";
            else tb.Text = _rawLogVisible ? "Readable Feed" : "Raw Log";
        }

        private UIElement BuildBottomDock()
        {
            StackPanel dock = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };

            _progressTrack = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = Theme.Brush("#18223C"),
                ClipToBounds = true
            };
            _progressFill = new Border
            {
                Height = 6,
                Width = 0,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(3),
                Background = Theme.AccentGradient()
            };
            _progressTrack.Child = _progressFill;
            dock.Children.Add(_progressTrack);

            _lblFooterStatus = new TextBlock
            {
                FontSize = 11,
                Foreground = Theme.TextSecondary,
                Margin = new Thickness(0, 7, 0, 10),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            dock.Children.Add(_lblFooterStatus);

            Grid btnRow = new Grid();
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.42, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

            _btnInstall = new Button
            {
                Template = Theme.PillButtonTemplate("primary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(12, 10, 12, 10),
                Content = new TextBlock { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Theme.Brush("#090E1C") }
            };
            _btnInstall.Click += delegate { StartInstallAction(); };

            _btnVerify = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 10, 10, 10),
                Content = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary }
            };
            _btnVerify.Click += delegate { StartVerifyAction(); };

            _btnRestartProxy = new Button
            {
                Template = Theme.PillButtonTemplate("secondary"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 10, 10, 10),
                Content = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary }
            };
            _btnRestartProxy.Click += delegate { StartRestartProxyAction(); };

            _btnUninstall = new Button
            {
                Template = Theme.PillButtonTemplate("danger"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 10, 10, 10),
                Content = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush("#FFDCEB") }
            };
            _btnUninstall.Click += delegate { StartUninstallAction(); };

            Grid.SetColumn(_btnInstall, 0);
            Grid.SetColumn(_btnVerify, 2);
            Grid.SetColumn(_btnRestartProxy, 4);
            Grid.SetColumn(_btnUninstall, 6);
            btnRow.Children.Add(_btnInstall);
            btnRow.Children.Add(_btnVerify);
            btnRow.Children.Add(_btnRestartProxy);
            btnRow.Children.Add(_btnUninstall);

            dock.Children.Add(btnRow);
            return dock;
        }

        private Border MakeCard()
        {
            return new Border
            {
                Background = Theme.GlassCardBrush(),
                BorderBrush = Theme.GlassBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(15, 11, 15, 11),
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private TextBlock MakeSectionLabel()
        {
            return new TextBlock
            {
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.AccentIce
            };
        }

        private TextBox MakeTextBox(string initial)
        {
            return new TextBox
            {
                Text = initial,
                Template = Theme.RoundedTextBoxTemplate(),
                Background = Theme.BgInput,
                Foreground = Theme.TextPrimary,
                CaretBrush = Theme.AccentIce,
                BorderBrush = Theme.BorderSoft,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 11.5,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private BitmapImage LoadAvatarBitmap()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.AvatarResource))
                {
                    if (s == null) return null;
                    MemoryStream ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { return null; }
        }

        private void SwitchTab(int index, bool animate)
        {
            _activeTab = index == 1 ? 1 : 0;
            Grid target = _activeTab == 0 ? _ctrlPanel : _logPanel;
            Grid other = _activeTab == 0 ? _logPanel : _ctrlPanel;
            other.Visibility = Visibility.Collapsed;
            target.Visibility = Visibility.Visible;
            StyleTabButton(_tabCtrlBtn, _activeTab == 0);
            StyleTabButton(_tabLogBtn, _activeTab == 1);

            if (animate)
            {
                TranslateTransform tt = target.RenderTransform as TranslateTransform;
                if (tt == null) { tt = new TranslateTransform(0, 0); target.RenderTransform = tt; }
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            }
            else
            {
                target.Opacity = 1.0;
            }
        }

        private void StyleTabButton(Button btn, bool active)
        {
            TextBlock tb = btn.Content as TextBlock;
            if (tb != null) tb.Foreground = active ? Theme.TextPrimary : Theme.TextMuted;
            btn.Template = active ? Theme.GhostButtonTemplate("#24365F", 8) : Theme.GhostButtonTemplate("#1A2542", 8);
            btn.Background = active ? Theme.Brush("#24365F") : Brushes.Transparent;
        }

        private void ApplyLocale()
        {
            if (_ru)
            {
                _lblSubtitle.Text = "Панель управления · Antigravity";
                _lblStatusIdeTitle.Text = "Antigravity";
                _lblStatusNodeTitle.Text = "Node.js";
                _lblStatusProxyTitle.Text = "Прокси";
                _lblStatusAgPatchTitle.Text = "AGPatch";
                _lblAgPatchBtn.Text = "AGPatch · Регион";
                _btnAgPatch.ToolTip = "Применить AGPatch v3.0.0 для Antigravity IDE и CLI (с бэкапом .orig)";
                _btnAgPatchRestore.ToolTip = "Откатить AGPatch (восстановить оригинальные .orig бэкапы)";

                ((TextBlock)_tabCtrlBtn.Content).Text = "Управление";
                ((TextBlock)_tabLogBtn.Content).Text = "Журнал";
                ((TextBlock)_langBtn.Content).Text = "RU | EN";

                _lblPathHeader.Text = "РАБОЧАЯ ПАПКА";
                ((TextBlock)_btnBrowse.Content).Text = "Обзор";

                _lblOptionsHeader.Text = "ПАРАМЕТРЫ";
                SetOptionText(0, "Автозапуск прокси с Windows", "Добавляет тихий ярлык в автозагрузку Windows, чтобы прокси включался сам без окон консоли.");
                SetOptionText(1, "Заморозить автообновления", "Запрещает Antigravity тихо обновляться и перезаписывать применённые патчи.");
                SetOptionText(2, "Кнопка AgArmor рядом с Settings", "Показывает компактный значок статуса AgArmor внизу левой панели.");
                SetOptionText(3, "Матовая ночная тема и скругление", "Включает тёмную матовую палитру интерфейса и скруглённые углы окна Antigravity на Windows 10/11.");
                SetOptionText(4, "Шрифт Comfortaa в Antigravity", "Применяет шрифт Comfortaa к интерфейсу и чату Antigravity, оставляя блоки кода моноширинными.");
                SetOptionText(5, "Безопасный аналог Steps (без обрывов)", "Отключает встроенный update_steps (который может обрывать запрос на чувствительных темах) и заменяет его локальным виджетом шагов AgArmor.");
                SetOptionText(6, "Безопасный режим Proxy-Only", "Не изменяет language_server.exe — работают только правила, хуки, маршрутизация и прокси.");
                SetOptionText(7, "Запустить и проверить после установки", "Автоматически откроет Antigravity и подтвердит, что прокси и слои активны.");

                _lblNetHeader.Text = "СЕТЬ И ПРОКСИ";
                _lblPort.Text = "Локальный порт";
                _lblUpstream.Text = "Внешний прокси (пусто = авто)";

                _feedEmptyHint.Text = "Здесь появится понятный ход действий — нажмите «Установить», «Проверить» или «Рестарт прокси».";
                ((TextBlock)_btnCopyLog.Content).Text = "Копировать";
                ((TextBlock)_btnOpenDir.Content).Text = "Папка";

                ((TextBlock)_btnInstall.Content).Text = "Установить";
                ((TextBlock)_btnVerify.Content).Text = "Проверить";
                ((TextBlock)_btnRestartProxy.Content).Text = "Рестарт прокси";
                ((TextBlock)_btnUninstall.Content).Text = "Удалить";

                if (!_busy) _lblFooterStatus.Text = "Готово · " + (_txtPath.Text ?? "");
            }
            else
            {
                _lblSubtitle.Text = "Control Center · Antigravity";
                _lblStatusIdeTitle.Text = "Antigravity";
                _lblStatusNodeTitle.Text = "Node.js";
                _lblStatusProxyTitle.Text = "Proxy";
                _lblStatusAgPatchTitle.Text = "AGPatch";
                _lblAgPatchBtn.Text = "AGPatch · Region";
                _btnAgPatch.ToolTip = "Apply AGPatch v3.0.0 to Antigravity Desktop IDE & CLI (with .orig backups)";
                _btnAgPatchRestore.ToolTip = "Restore AGPatch (.orig stock backups)";

                ((TextBlock)_tabCtrlBtn.Content).Text = "Controls";
                ((TextBlock)_tabLogBtn.Content).Text = "Activity";
                ((TextBlock)_langBtn.Content).Text = "EN | RU";

                _lblPathHeader.Text = "WORKSPACE DIRECTORY";
                ((TextBlock)_btnBrowse.Content).Text = "Browse";

                _lblOptionsHeader.Text = "OPTIONS";
                SetOptionText(0, "Autostart proxy with Windows", "Adds a silent Startup shortcut so the local proxy starts automatically without console windows.");
                SetOptionText(1, "Freeze auto-updates", "Locks app-update.yml so background updates do not wipe applied patches.");
                SetOptionText(2, "AgArmor pill next to Settings", "Shows a compact frosted status pill docked in the bottom sidebar.");
                SetOptionText(3, "Frosted theme & rounded corners", "Applies the midnight glass palette and rounded Antigravity window corners on Windows 10/11.");
                SetOptionText(4, "Comfortaa font in Antigravity", "Applies Comfortaa to Antigravity UI and chat while keeping code blocks monospace.");
                SetOptionText(5, "Safe Steps analogue (anti-abort)", "Disables native update_steps tool calls (preventing aborts on sensitive terms) and replaces them with AgArmor's local frosted-glass steps tracker.");
                SetOptionText(6, "Proxy-Only Safe Mode", "Leaves language_server.exe untouched; keeps rules, hooks, ASAR routing, and proxy.");
                SetOptionText(7, "Launch & verify after install", "Starts Antigravity automatically and checks that all layers and proxy routing respond.");

                _lblNetHeader.Text = "NETWORK & PROXY";
                _lblPort.Text = "Local Port";
                _lblUpstream.Text = "Upstream Proxy (blank = auto)";

                _feedEmptyHint.Text = "Step-by-step progress appears here — click Install, Verify, or Restart Proxy.";
                ((TextBlock)_btnCopyLog.Content).Text = "Copy";
                ((TextBlock)_btnOpenDir.Content).Text = "Folder";

                ((TextBlock)_btnInstall.Content).Text = "Install / Update";
                ((TextBlock)_btnVerify.Content).Text = "Verify";
                ((TextBlock)_btnRestartProxy.Content).Text = "Restart Proxy";
                ((TextBlock)_btnUninstall.Content).Text = "Uninstall";

                if (!_busy) _lblFooterStatus.Text = "Ready · " + (_txtPath.Text ?? "");
            }
            UpdateNetSummary();
            UpdateRawToggleLabel();
        }

        private void SetOptionText(int i, string title, string desc)
        {
            _optTitles[i].Text = title;
            _optDescs[i].Text = desc;
        }

        private void OnDragMove(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) { try { DragMove(); } catch { } }
        }

        private void OnBrowseFolder(object sender, RoutedEventArgs e)
        {
            using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.SelectedPath = Directory.Exists(_txtPath.Text) ? _txtPath.Text : @"C:\Tools";
                dlg.Description = _ru ? "Выберите папку AgArmor" : "Choose AgArmor folder";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _txtPath.Text = dlg.SelectedPath;
                    ApplyLocale();
                }
            }
        }

        private void SetChip(Ellipse dot, TextBlock label, SolidColorBrush brush, string text)
        {
            dot.Fill = brush;
            label.Text = text;
        }

        private void RefreshEnvironmentAsync()
        {
            int port = ParsePort();
            string installDir = (_txtPath != null ? (_txtPath.Text ?? "") : "").Trim();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string host = CoreEngine.FindAntigravityRoot();
                string ver = CoreEngine.ReadAsarVersion(host);
                string node = CoreEngine.GetNodeVersion();
                bool proxy = CoreEngine.IsPortOpen(port);
                AgPatchRunSummary ag = CoreEngine.QueryAgPatchStatus(installDir);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!string.IsNullOrEmpty(host))
                        SetChip(_dotIde, _lblStatusIdeVal, Theme.StatusOk, !string.IsNullOrEmpty(ver) ? ("v" + ver) : (_ru ? "Найдена" : "Found"));
                    else
                        SetChip(_dotIde, _lblStatusIdeVal, Theme.StatusWarn, _ru ? "Не найдена" : "Not found");

                    if (!string.IsNullOrEmpty(node))
                        SetChip(_dotNode, _lblStatusNodeVal, Theme.StatusOk, node);
                    else
                        SetChip(_dotNode, _lblStatusNodeVal, Theme.StatusWarn, _ru ? "Установится" : "Auto-install");

                    if (proxy)
                        SetChip(_dotProxy, _lblStatusProxyVal, Theme.StatusOk, ":" + port + (_ru ? " Активен" : " Live"));
                    else
                        SetChip(_dotProxy, _lblStatusProxyVal, Theme.StatusIdle, _ru ? "Выкл" : "Off");

                    UpdateAgPatchChip(ag);
                }));
            });
        }

        private void UpdateAgPatchChip(AgPatchRunSummary ag)
        {
            if (ag == null || !ag.Parsed || ag.Targets.Count == 0)
            {
                SetChip(_dotAgPatch, _lblStatusAgPatchVal, Theme.StatusIdle, _ru ? "Готов" : "Ready");
                return;
            }
            int found = 0;
            int allPatched = 0;
            List<string> parts = new List<string>();
            for (int i = 0; i < ag.Targets.Count; i++)
            {
                AgPatchTargetInfo ti = ag.Targets[i];
                if (!ti.Exists) continue;
                found++;
                int total = ti.PatchedCount + ti.StockCount;
                string tag = (ti.Kind == "cli") ? "CLI" : "IDE";
                if (ti.Status == "patched") allPatched++;
                parts.Add(tag + " " + ti.PatchedCount + "/" + total);
            }
            if (found == 0)
            {
                SetChip(_dotAgPatch, _lblStatusAgPatchVal, Theme.StatusIdle, _ru ? "Нет целей" : "No targets");
                return;
            }
            string summary = string.Join(" · ", parts.ToArray());
            SolidColorBrush brush = (allPatched == found) ? Theme.StatusOk : Theme.StatusWarn;
            SetChip(_dotAgPatch, _lblStatusAgPatchVal, brush, summary);
        }

        private int ParsePort()
        {
            int p;
            if (_txtPort != null && int.TryParse((_txtPort.Text ?? "").Trim(), out p) && p >= 1024 && p <= 65535) return p;
            return 50100;
        }

        private AppOptions ReadOptions()
        {
            AppOptions o = new AppOptions();
            o.InstallDir = (_txtPath.Text ?? @"C:\Tools\AgArmor").Trim();
            if (string.IsNullOrEmpty(o.InstallDir)) o.InstallDir = @"C:\Tools\AgArmor";
            o.AutostartProxy = _chkAutostart.IsChecked == true;
            o.FreezeUpdates = _chkFreeze.IsChecked == true;
            o.ShowBadge = _chkBadge.IsChecked == true;
            o.DarkTheme = _chkDarkTheme.IsChecked == true;
            o.ComfortaaFont = _chkComfortaaFont.IsChecked == true;
            o.SafeStepsAnalogue = _chkSafeSteps.IsChecked == true;
            o.ProxyOnly = _chkProxyOnly.IsChecked == true;
            o.LaunchAndVerify = _chkLaunch.IsChecked == true;
            o.ProxyPort = ParsePort();
            o.UpstreamProxy = (_txtUpstream.Text ?? "").Trim();
            return o;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _btnInstall.IsEnabled = !busy;
            _btnVerify.IsEnabled = !busy;
            _btnRestartProxy.IsEnabled = !busy;
            _btnUninstall.IsEnabled = !busy;
            if (_btnAgPatch != null) _btnAgPatch.IsEnabled = !busy;
            if (_btnAgPatchRestore != null) _btnAgPatchRestore.IsEnabled = !busy;
            _btnBrowse.IsEnabled = !busy;
            _txtPath.IsEnabled = !busy;
            _txtPort.IsEnabled = !busy;
            _txtUpstream.IsEnabled = !busy;
        }

        private void SetStatus(string text)
        {
            Dispatcher.BeginInvoke(new Action(delegate { _lblFooterStatus.Text = text; }));
        }

        private void SetProgress(double ratio, string statusText)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                double maxW = _progressTrack.ActualWidth > 0 ? _progressTrack.ActualWidth : 540.0;
                double targetW = maxW * Math.Max(0.0, Math.Min(1.0, ratio));
                if (_previewMode)
                {
                    _progressFill.Width = targetW;
                }
                else
                {
                    DoubleAnimation anim = new DoubleAnimation(targetW, TimeSpan.FromMilliseconds(260));
                    anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                    _progressFill.BeginAnimation(FrameworkElement.WidthProperty, anim);
                }
                if (statusText != null) _lblFooterStatus.Text = statusText;
            }));
        }

        private void ClearJournal()
        {
            lock (_rawLogBuffer) { _rawLogBuffer.Length = 0; }
            lock (_humanLogBuffer) { _humanLogBuffer.Length = 0; }
            Action act = delegate
            {
                _feedStack.Children.Clear();
                _feedEmptyHint.Visibility = Visibility.Visible;
                _rawLogBox.Clear();
            };
            if (Dispatcher.CheckAccess()) act(); else Dispatcher.BeginInvoke(act);
        }

        private void AppendRaw(string line)
        {
            if (line == null) return;
            lock (_rawLogBuffer) { _rawLogBuffer.AppendLine(line); }
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _rawLogBox.AppendText(line + Environment.NewLine);
                _rawLogBox.ScrollToEnd();
            }));
        }

        private void AddJournalEntry(string kind, string title, string detail, bool animate)
        {
            string ts = DateTime.Now.ToString("HH:mm:ss");
            lock (_humanLogBuffer) { _humanLogBuffer.AppendLine("[" + ts + "] " + title + (string.IsNullOrEmpty(detail) ? "" : " — " + detail)); }

            Action act = delegate
            {
                _feedEmptyHint.Visibility = Visibility.Collapsed;

                SolidColorBrush accent = Theme.AccentIce;
                SolidColorBrush badgeBg = Theme.Brush("#1A294D");
                string iconData = "M 0,4 L 8,4 M 4,0 L 4,8";
                if (kind == "ok")
                {
                    accent = Theme.StatusOk;
                    badgeBg = Theme.Brush("#143326");
                    iconData = "M 0,4.5 L 3.2,7.8 L 9.5,1";
                }
                else if (kind == "warn")
                {
                    accent = Theme.StatusWarn;
                    badgeBg = Theme.Brush("#332814");
                    iconData = "M 4.5,0.5 L 4.5,5.5 M 4.5,8 L 4.5,8.2";
                }
                else if (kind == "err")
                {
                    accent = Theme.StatusErr;
                    badgeBg = Theme.Brush("#381523");
                    iconData = "M 1,1 L 8,8 M 8,1 L 1,8";
                }
                else
                {
                    iconData = "M 0,4.5 L 9,4.5 M 5.5,1 L 9,4.5 L 5.5,8";
                }

                Border item = new Border
                {
                    Background = Theme.Brush("#101930"),
                    BorderBrush = Theme.Brush("#243A66"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(11, 8, 11, 8),
                    Margin = new Thickness(0, 0, 0, 7),
                    RenderTransform = new TranslateTransform(0, 0)
                };

                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border badge = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = badgeBg,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                    Child = Theme.VectorIcon(iconData, 10, accent, 1.9)
                };

                StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textCol.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.TextPrimary
                });
                if (!string.IsNullOrEmpty(detail))
                {
                    textCol.Children.Add(new TextBlock
                    {
                        Text = detail,
                        FontSize = 10.5,
                        Foreground = Theme.TextSecondary,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                }

                TextBlock timeLbl = new TextBlock
                {
                    Text = ts,
                    FontSize = 10,
                    Foreground = Theme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(10, 2, 0, 0)
                };

                Grid.SetColumn(badge, 0);
                Grid.SetColumn(textCol, 1);
                Grid.SetColumn(timeLbl, 2);
                row.Children.Add(badge);
                row.Children.Add(textCol);
                row.Children.Add(timeLbl);
                item.Child = row;
                _feedStack.Children.Add(item);
                _feedScroll.ScrollToEnd();

                if (animate && !_previewMode)
                {
                    CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    item.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                    ((TranslateTransform)item.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                }
            };

            if (Dispatcher.CheckAccess()) act(); else Dispatcher.BeginInvoke(act);
        }

        private void StartInstallAction()
        {
            if (_busy) return;
            AppOptions opts = ReadOptions();
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.08, _ru ? "Подготовка..." : "Preparing...");
            AddJournalEntry("info", _ru ? "Старт установки AgArmor" : "Starting AgArmor setup", opts.InstallDir, true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // 1. Node.js
                    SetProgress(0.16, _ru ? "Проверка Node.js..." : "Checking Node.js...");
                    string nodeVer = CoreEngine.GetNodeVersion();
                    if (string.IsNullOrEmpty(nodeVer))
                    {
                        AddJournalEntry("info", _ru ? "Установка Node.js LTS" : "Installing Node.js LTS", _ru ? "Загрузка через winget..." : "Downloading via winget...", true);
                        string o, e;
                        int wrc = CoreEngine.RunProcess("winget",
                            "install -e --id OpenJS.NodeJS.LTS --accept-source-agreements --accept-package-agreements",
                            null, out o, out e, AppendRaw);
                        if (wrc != 0) throw new Exception(_ru ? "Нужен Node.js 20+. Установите с nodejs.org и повторите." : "Node.js 20+ is required. Install from nodejs.org and retry.");
                        string machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
                        string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
                        Environment.SetEnvironmentVariable("Path", machinePath + ";" + userPath);
                        nodeVer = CoreEngine.GetNodeVersion();
                    }
                    AddJournalEntry("ok", _ru ? "Node.js готов" : "Node.js ready", (_ru ? "Версия " : "Version ") + (nodeVer ?? "LTS"), true);

                    // 2. Extract files & write config
                    SetProgress(0.30, _ru ? "Распаковка файлов..." : "Extracting files...");
                    CoreEngine.ExtractPayload(opts.InstallDir, AppendRaw);
                    CoreEngine.ApplyConfig(opts.InstallDir, opts);
                    AddJournalEntry("ok", _ru ? "Файлы и настройки сохранены" : "Files & settings saved",
                        (_ru ? "Порт прокси: " : "Proxy port: ") + opts.ProxyPort + (opts.ProxyOnly ? " (Proxy-Only)" : ""), true);

                    string cli = "\"" + System.IO.Path.Combine(opts.InstallDir, "bin", "agarmor.mjs") + "\"";

                    // 3. Detect Antigravity & profile
                    SetProgress(0.45, _ru ? "Поиск Antigravity..." : "Checking Antigravity...");
                    string probeOut, probeErr;
                    int prc = CoreEngine.RunProcess("node", cli + " host probe --json", opts.InstallDir, out probeOut, out probeErr, null);
                    AppendRaw(probeOut);
                    if (prc != 0 || string.IsNullOrWhiteSpace(probeOut))
                        throw new Exception(_ru ? "Antigravity не найдена. Запустите её хотя бы один раз перед установкой." : "Antigravity not detected. Launch it once before installing.");
                    Match vm = Regex.Match(probeOut, "\"hostVersion\"\\s*:\\s*\"([^\"]+)\"");
                    string hv = vm.Success ? ("v" + vm.Groups[1].Value) : "";
                    if (probeOut.Contains("\"synthesized\": true") || probeOut.Contains("\"synthesized\":true"))
                    {
                        AddJournalEntry("info", _ru ? "Адаптация под новую версию" : "Adapting to new release", hv, true);
                        string ao, ae;
                        CoreEngine.RunProcess("node", cli + " autoprofile --apply", opts.InstallDir, out ao, out ae, AppendRaw);
                    }
                    AddJournalEntry("ok", _ru ? "Antigravity найдена" : "Antigravity detected",
                        !string.IsNullOrEmpty(hv) ? ((_ru ? "Версия " : "Version ") + hv + (_ru ? ", профиль совместим" : ", profile ready")) : (_ru ? "Профиль совместим" : "Profile ready"), true);

                    // 4. Close IDE & install layers
                    SetProgress(0.62, _ru ? "Применение патчей и темы..." : "Applying layers & theme...");
                    CoreEngine.StopAntigravityProcesses(AppendRaw);

                    string layersArg = opts.FreezeUpdates
                        ? ""
                        : (opts.ProxyOnly ? " --layer=baseline,rules,hooks,ide" : " --layer=baseline,rules,hooks,ide,binary");
                    string proxyOnlyArg = opts.ProxyOnly ? " --proxy-only" : "";
                    string io, ie;
                    int irc = CoreEngine.RunProcess("node", cli + " install --apply --force" + proxyOnlyArg + layersArg,
                        opts.InstallDir, out io, out ie, AppendRaw);
                    if (irc != 0)
                    {
                        string detail = "";
                        string merged = (ie ?? "") + "\n" + (io ?? "");
                        string[] lines = merged.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int li = lines.Length - 1; li >= 0; li--)
                        {
                            string ln = lines[li].Trim();
                            if (ln.Contains("ERROR") || ln.Contains("blocked") || ln.Contains("locked") || ln.Contains("no-original"))
                            {
                                detail = " [" + (ln.Length > 90 ? ln.Substring(0, 90) + "..." : ln) + "]";
                                break;
                            }
                        }
                        throw new Exception((_ru ? "Не удалось применить слои" : "Layer installation failed") + detail + (_ru ? " (подробности в «Тех. лог»)." : " (inspect Raw Log)."));
                    }

                    int actualPort = CoreEngine.ReadProxyPort(opts.InstallDir, opts.ProxyPort);
                    if (actualPort != opts.ProxyPort)
                    {
                        int prevPort = opts.ProxyPort;
                        opts.ProxyPort = actualPort;
                        Dispatcher.BeginInvoke(new Action(delegate { if (_txtPort != null) _txtPort.Text = actualPort.ToString(); }));
                        AddJournalEntry("warn", _ru ? "Порт прокси смещён" : "Proxy port shifted",
                            (_ru ? "Занятый порт " : "Busy port ") + prevPort + " -> " + actualPort, true);
                    }

                    if (!opts.FreezeUpdates)
                    {
                        string uo, ue;
                        CoreEngine.RunProcess("node", cli + " update unfreeze --apply", opts.InstallDir, out uo, out ue, AppendRaw);
                    }
                    AddJournalEntry("ok", _ru ? "Слои и оформление установлены" : "Layers & theme applied",
                        opts.DarkTheme
                            ? (_ru ? "Патчи, хуки и матовая тема применены, бэкапы сохранены" : "Patches, hooks & midnight theme active with backups")
                            : (_ru ? "Патчи и хуки применены, бэкапы сохранены" : "Patches & hooks active with backups"), true);

                    // 5. Proxy & autostart
                    SetProgress(0.80, _ru ? "Запуск локального прокси..." : "Starting local proxy...");
                    string do1, de1;
                    int drc = CoreEngine.RunProcess("node", cli + " divert restart", opts.InstallDir, out do1, out de1, AppendRaw);
                    if (drc != 0)
                    {
                        string ro, re;
                        CoreEngine.RunProcess("node", cli + " rollback --layer=ide --apply", opts.InstallDir, out ro, out re, AppendRaw);
                        throw new Exception(_ru ? "Прокси не запустился на порту " + opts.ProxyPort + " (изменения IDE откачены)." : "Proxy failed on port " + opts.ProxyPort + " (IDE rolled back).");
                    }
                    CoreEngine.ConfigureStartupShortcut(opts.InstallDir, opts.AutostartProxy, AppendRaw);
                    AddJournalEntry("ok", _ru ? "Локальный прокси запущен" : "Local proxy running",
                        (_ru ? "Порт " : "Port ") + opts.ProxyPort + (opts.AutostartProxy ? (_ru ? ", автозапуск включён" : ", autostart enabled") : ""), true);

                    // 6. Launch & verify
                    if (opts.LaunchAndVerify)
                    {
                        SetProgress(0.92, _ru ? "Запуск Antigravity и проверка..." : "Launching & verifying...");
                        string lo, le;
                        CoreEngine.RunProcess("node", cli + " app start --cdp=9222", opts.InstallDir, out lo, out le, AppendRaw);
                        Thread.Sleep(4500);
                        string vo, ve;
                        int vr = CoreEngine.RunProcess("node", cli + " verify" + (opts.ProxyOnly ? " --layer=ide" : ""), opts.InstallDir, out vo, out ve, AppendRaw);
                        AddJournalEntry(vr == 0 ? "ok" : "warn",
                            vr == 0 ? (_ru ? "Проверка пройдена" : "Verification passed") : (_ru ? "Проверка с замечаниями" : "Verified with warnings"),
                            vr == 0 ? (_ru ? "Antigravity запущена, прокси и слои в порядке" : "Antigravity launched, proxy & layers aligned") : (_ru ? "Откройте «Тех. лог» для деталей" : "Inspect Raw Log for details"), true);
                    }

                    SetProgress(1.0, _ru ? "Готово! Откройте новый чат (+) в Antigravity." : "All set! Open a new conversation (+) in Antigravity.");
                    AddJournalEntry("ok", _ru ? "Установка завершена" : "Setup complete", _ru ? "Откройте новый чат (+) в Antigravity" : "Open a new conversation (+) in Antigravity", true);
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка установки" : "Setup failed", ex.Message, true);
                    SetProgress(0.0, (_ru ? "Ошибка: " : "Failed: ") + ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }

        private void StartVerifyAction()
        {
            if (_busy) return;
            AppOptions opts = ReadOptions();
            string cliFile = System.IO.Path.Combine(opts.InstallDir, "bin", "agarmor.mjs");
            if (!File.Exists(cliFile))
            {
                SetStatus(_ru ? "Сначала установите AgArmor в выбранную папку." : "Install AgArmor into the selected folder first.");
                return;
            }
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.25, _ru ? "Проверка состояния..." : "Checking status...");
            AddJournalEntry("info", _ru ? "Запущена диагностика" : "Running diagnostics", opts.InstallDir, true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string cli = "\"" + cliFile + "\"";
                    string o, e;
                    int r0 = CoreEngine.RunProcess("node", cli + " doctor", opts.InstallDir, out o, out e, AppendRaw);
                    AddJournalEntry(r0 == 0 ? "ok" : "warn",
                        _ru ? "Среда и файлы" : "Environment check",
                        r0 == 0 ? (_ru ? "Antigravity, Node.js и хуки в порядке" : "Antigravity, Node.js, and hooks OK") : (_ru ? "Есть замечания — см. «Тех. лог»" : "Warnings found — inspect Raw Log"), true);

                    SetProgress(0.60, _ru ? "Проверка патчей IDE..." : "Checking IDE patches...");
                    int r1 = CoreEngine.RunProcess("node", cli + " verify", opts.InstallDir, out o, out e, AppendRaw);
                    AddJournalEntry(r1 == 0 ? "ok" : "warn",
                        _ru ? "Слои совместимости" : "Compatibility layers",
                        r1 == 0 ? (_ru ? "Патчи и резервные копии проверены" : "Patches and backups verified clean") : (_ru ? "Требуется повторная установка или перезапуск IDE" : "Re-install or IDE restart recommended"), true);

                    SetProgress(0.88, _ru ? "Проверка прокси..." : "Checking proxy...");
                    int r2 = CoreEngine.RunProcess("node", cli + " divert status", opts.InstallDir, out o, out e, AppendRaw);
                    bool proxyUp = (r2 == 0) || CoreEngine.IsPortOpen(opts.ProxyPort);
                    AddJournalEntry(proxyUp ? "ok" : "err",
                        _ru ? "Локальный прокси" : "Local proxy",
                        proxyUp ? ((_ru ? "Активен на 127.0.0.1:" : "Listening on 127.0.0.1:") + opts.ProxyPort) : (_ru ? "Прокси не отвечает — нажмите «Рестарт прокси»" : "Proxy not running — click Restart Proxy"), true);

                    bool ok = (r0 == 0 && r1 == 0 && proxyUp);
                    SetProgress(1.0, ok
                        ? (_ru ? "Проверка пройдена: всё работает штатно." : "Verification passed: everything is healthy.")
                        : (_ru ? "Проверка завершена с предупреждениями." : "Verification completed with warnings."));
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка проверки" : "Verify error", ex.Message, true);
                    SetProgress(0.0, ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }

        private void StartRestartProxyAction()
        {
            if (_busy) return;
            AppOptions opts = ReadOptions();
            string cliFile = System.IO.Path.Combine(opts.InstallDir, "bin", "agarmor.mjs");
            if (!File.Exists(cliFile))
            {
                SetStatus(_ru ? "Папка AgArmor не найдена." : "AgArmor directory not found.");
                return;
            }
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.45, _ru ? "Перезапуск прокси..." : "Restarting proxy...");
            AddJournalEntry("info", _ru ? "Перезапуск прокси" : "Restarting local proxy", (_ru ? "Порт " : "Port ") + opts.ProxyPort, true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    CoreEngine.ApplyConfig(opts.InstallDir, opts);
                    string o, e;
                    int rc = CoreEngine.RunProcess("node", "\"" + cliFile + "\" divert restart", opts.InstallDir, out o, out e, AppendRaw);
                    if (rc == 0)
                    {
                        AddJournalEntry("ok", _ru ? "Прокси перезапущен" : "Proxy restarted", (_ru ? "Слушает 127.0.0.1:" : "Listening on 127.0.0.1:") + opts.ProxyPort, true);
                        SetProgress(1.0, _ru ? "Прокси перезапущен на порту " + opts.ProxyPort : "Proxy restarted on port " + opts.ProxyPort);
                    }
                    else
                    {
                        AddJournalEntry("err", _ru ? "Не удалось запустить прокси" : "Proxy restart failed", _ru ? "Подробности в «Тех. лог»" : "Inspect Raw Log for details", true);
                        SetProgress(0.0, _ru ? "Ошибка перезапуска прокси." : "Failed to restart proxy.");
                    }
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка" : "Error", ex.Message, true);
                    SetProgress(0.0, ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }

        private void StartUninstallAction()
        {
            if (_busy) return;
            MessageBoxResult ans = MessageBox.Show(
                _ru ? "Откатить все изменения AgArmor, остановить прокси, убрать автозапуск и вернуть оригинальные файлы Antigravity?"
                    : "Rollback all AgArmor changes, stop the local proxy, remove autostart, and restore original Antigravity files?",
                "AgArmor", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ans != MessageBoxResult.Yes) return;

            AppOptions opts = ReadOptions();
            string cliFile = System.IO.Path.Combine(opts.InstallDir, "bin", "agarmor.mjs");
            if (!File.Exists(cliFile))
            {
                SetStatus(_ru ? "Папка AgArmor не найдена." : "AgArmor directory not found.");
                return;
            }
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.30, _ru ? "Удаление и восстановление..." : "Uninstalling & restoring...");
            AddJournalEntry("info", _ru ? "Запущен откат AgArmor" : "Starting AgArmor rollback", _ru ? "Закрытие процессов и восстановление оригиналов..." : "Closing processes and restoring backups...", true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    CoreEngine.StopAntigravityProcesses(AppendRaw);
                    string o, e;
                    int rc = CoreEngine.RunProcess("node", "\"" + cliFile + "\" uninstall --apply", opts.InstallDir, out o, out e, AppendRaw);
                    CoreEngine.ConfigureStartupShortcut(opts.InstallDir, false, AppendRaw);
                    if (rc == 0)
                    {
                        AddJournalEntry("ok", _ru ? "AgArmor полностью удалён" : "AgArmor uninstalled", _ru ? "Оригинальные файлы Antigravity восстановлены, прокси остановлен" : "Original Antigravity files restored, proxy stopped", true);
                        SetProgress(1.0, _ru ? "AgArmor удалён; оригиналы восстановлены." : "AgArmor uninstalled; pristine files restored.");
                    }
                    else
                    {
                        AddJournalEntry("warn", _ru ? "Удаление с предупреждениями" : "Uninstall completed with warnings", _ru ? "Проверьте «Тех. лог»" : "Inspect Raw Log for details", true);
                        SetProgress(1.0, _ru ? "Удаление завершено с замечаниями." : "Uninstall finished with warnings.");
                    }
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка удаления" : "Uninstall error", ex.Message, true);
                    SetProgress(0.0, ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }

        private void StartAgPatchAction()
        {
            if (_busy) return;
            AppOptions opts = ReadOptions();
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.25, _ru ? "Запуск AGPatch v3.0.0 (IDE + CLI)..." : "Running AGPatch v3.0.0 (IDE + CLI)...");
            AddJournalEntry("info",
                _ru ? "Запуск AGPatch v3.0.0" : "Starting AGPatch v3.0.0",
                _ru ? "Поиск и патчинг Antigravity IDE (language_server.exe) и CLI (agy.exe)..." : "Scanning and patching Antigravity IDE (language_server.exe) and CLI (agy.exe)...",
                true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string exe = CoreEngine.EnsureAgPatchExe(opts.InstallDir);
                    AppendRaw("AGPatch executable: " + exe);
                    string o, e;
                    int rc = CoreEngine.RunProcess(exe, "--all --json", System.IO.Path.GetDirectoryName(exe), out o, out e, AppendRaw);
                    AgPatchRunSummary sum = CoreEngine.ParseAgPatchJson(o);

                    int foundCount = 0;
                    int okCount = 0;
                    if (sum.Parsed && sum.Targets.Count > 0)
                    {
                        for (int i = 0; i < sum.Targets.Count; i++)
                        {
                            AgPatchTargetInfo ti = sum.Targets[i];
                            string title = (ti.Kind == "cli") ? "Antigravity CLI (agy.exe)" : "Antigravity IDE (language_server.exe)";

                            if (!ti.Exists)
                            {
                                AddJournalEntry("info", title, _ru ? "Не установлен — пропущено" : "Not installed — skipped", true);
                                continue;
                            }
                            foundCount++;
                            int total = ti.PatchedCount + ti.StockCount;
                            string msStr = ((int)Math.Round(ti.ScanMs)).ToString(CultureInfo.InvariantCulture) + " ms";
                            if (ti.ExitCode == 0 && ti.Status == "patched")
                            {
                                okCount++;
                                string detail = (_ru ? "Пропатчено " : "Patched ") + ti.PatchedCount + "/" + total
                                    + " (" + ti.Engine + ", " + msStr + ")"
                                    + (ti.BackupCreated ? (_ru ? " · создан бэкап .orig" : " · .orig backup created") : "");
                                AddJournalEntry("ok", title, detail, true);
                            }
                            else
                            {
                                AddJournalEntry("err", title, !string.IsNullOrEmpty(ti.Message) ? ti.Message : (_ru ? "Ошибка патчинга (код " + ti.ExitCode + ")" : "Patch failed (exit " + ti.ExitCode + ")"), true);
                            }
                        }
                    }

                    if (foundCount == 0)
                    {
                        AddJournalEntry("warn",
                            _ru ? "Цели не найдены" : "No targets found",
                            _ru ? "Не найдены ни language_server.exe, ни agy.exe" : "Neither language_server.exe nor agy.exe was found",
                            true);
                        SetProgress(0.0, _ru ? "AGPatch: бинарники не найдены." : "AGPatch: no target binaries found.");
                    }
                    else if (okCount == foundCount)
                    {
                        SetProgress(1.0, _ru ? "AGPatch завершён: " + okCount + "/" + foundCount + " целей готовы." : "AGPatch complete: " + okCount + "/" + foundCount + " targets patched.");
                    }
                    else
                    {
                        SetProgress(1.0, _ru ? "AGPatch завершён с предупреждениями (код " + rc + ")." : "AGPatch finished with warnings (exit " + rc + ").");
                    }
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка AGPatch" : "AGPatch error", ex.Message, true);
                    SetProgress(0.0, ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }

        private void StartAgPatchRestoreAction()
        {
            if (_busy) return;
            MessageBoxResult ans = MessageBox.Show(
                _ru ? "Откатить AGPatch и восстановить оригинальные .orig бэкапы для Antigravity IDE и CLI?"
                    : "Restore original .orig stock backups created by AGPatch for Antigravity IDE and CLI?",
                "AGPatch", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ans != MessageBoxResult.Yes) return;

            AppOptions opts = ReadOptions();
            SetBusy(true);
            SwitchTab(1, true);
            ClearJournal();
            SetProgress(0.30, _ru ? "Восстановление бэкапов AGPatch..." : "Restoring AGPatch backups...");
            AddJournalEntry("info",
                _ru ? "Откат AGPatch" : "Restoring AGPatch backups",
                _ru ? "Возврат оригинальных бинарников из .orig..." : "Restoring original binaries from .orig...",
                true);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string exe = CoreEngine.EnsureAgPatchExe(opts.InstallDir);
                    string o, e;
                    CoreEngine.RunProcess(exe, "--all --restore --json", System.IO.Path.GetDirectoryName(exe), out o, out e, AppendRaw);
                    AgPatchRunSummary sum = CoreEngine.ParseAgPatchJson(o);

                    int restored = 0;
                    int found = 0;
                    if (sum.Parsed && sum.Targets.Count > 0)
                    {
                        for (int i = 0; i < sum.Targets.Count; i++)
                        {
                            AgPatchTargetInfo ti = sum.Targets[i];
                            string title = (ti.Kind == "cli") ? "Antigravity CLI (agy.exe)" : "Antigravity IDE (language_server.exe)";
                            if (!ti.Exists)
                            {
                                AddJournalEntry("info", title, _ru ? "Не установлен — пропущено" : "Not installed — skipped", true);
                                continue;
                            }
                            found++;
                            if (ti.ExitCode == 0)
                            {
                                restored++;
                                AddJournalEntry("ok", title, !string.IsNullOrEmpty(ti.Message) ? ti.Message : (_ru ? "Восстановлен из .orig" : "Restored from .orig"), true);
                            }
                            else
                            {
                                AddJournalEntry("warn", title, !string.IsNullOrEmpty(ti.Message) ? ti.Message : (_ru ? "Нет подходящего .orig бэкапа" : "No matching .orig backup"), true);
                            }
                        }
                    }

                    SetProgress(1.0, (found > 0 && restored == found)
                        ? (_ru ? "AGPatch откачен: оригиналы восстановлены." : "AGPatch restored: original binaries recovered.")
                        : (_ru ? "Откат AGPatch завершён (проверьте журнал)." : "AGPatch restore finished (check Activity)."));
                }
                catch (Exception ex)
                {
                    AppendRaw("[ERROR] " + ex.Message);
                    AddJournalEntry("err", _ru ? "Ошибка отката AGPatch" : "AGPatch restore error", ex.Message, true);
                    SetProgress(0.0, ex.Message);
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { SetBusy(false); RefreshEnvironmentAsync(); }));
                }
            });
        }
    }
}
