using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;

// package.ps1 also loads this file with Add-Type and feeds it the reopened ZIP.
public sealed class ReleaseAudit {
    static readonly byte[] Png = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
    static readonly string[] ReferenceFields = { "image", "clickSound", "pressSound", "tapSound" };
    readonly HashSet<string> entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly string userProfile = Environment.GetEnvironmentVariable("USERPROFILE")
        ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    string catalog;

    public static bool HasPersonalPathLeak(string content, string userProfile) {
        if (string.IsNullOrEmpty(content) || string.IsNullOrWhiteSpace(userProfile)) return false;
        string profile = userProfile.Replace('\\', '/').TrimEnd('/');
        // Also match backslashes escaped in JSON strings.
        return profile.Length != 0 && content.Replace(@"\\", @"\").Replace('\\', '/')
            .IndexOf(profile, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static void CheckVersion(string root, string file, string pattern, string version) {
        Match match = Regex.Match(File.ReadAllText(Path.Combine(root, file)), pattern);
        if (!match.Success || match.Groups[1].Value != version)
            throw new InvalidDataException("Version mismatch between plugin.json (" + version + ") and " + file);
    }

    public static void CheckVersions(string root, string version) {
        if (string.IsNullOrWhiteSpace(version)) throw new InvalidDataException("Missing plugin.json version");
        CheckVersion(root, "src/Program.cs", @"\bversion\s*=\s*""([^""]+)""", version);
        CheckVersion(root, "src/WidgetMenu.xaml", @"\bText=""Hakimi Plugin v([^""]+)""", version);
        CheckVersion(root, "src/ErrorLog.cs", @"\bappVersion\s*=\s*""([^""]+)""", version);
        CheckVersion(root, "tests/Regression.cs", @"\bErrorLog\.Configure\(\s*errFile\s*,\s*""([^""]+)""\s*\)", version);
    }

    static void CheckHeader(string name, Stream stream, bool png) {
        // A ZIP stream may return fewer bytes than requested in a single read.
        int size = png ? Png.Length : 12;
        byte[] bytes = new BinaryReader(stream).ReadBytes(size);
        if (bytes.Length != size) throw new InvalidDataException("Truncated header: " + name);
        if (png) {
            for (int i = 0; i < Png.Length; i++)
                if (bytes[i] != Png[i]) throw new InvalidDataException("Invalid PNG signature: " + name);
        } else if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE") {
            throw new InvalidDataException("Invalid WAV signature: " + name);
        }
    }

    public void CheckEntry(string name, long length, Stream stream) {
        if (!entries.Add(name)) throw new InvalidDataException("Duplicate package entry: " + name);
        if (length <= 0) throw new InvalidDataException("Empty package entry: " + name);
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext == ".png" || ext == ".wav") {
            CheckHeader(name, stream, ext == ".png");
        } else if (ext == ".clip") {
            try {
                if (Geometry.Parse(new StreamReader(stream).ReadToEnd()).IsEmpty())
                    throw new InvalidDataException("Empty geometry: " + name);
            } catch (FormatException ex) {
                throw new InvalidDataException("Invalid clip geometry: " + name, ex);
            }
        } else if (ext == ".json" || ext == ".md" || ext == ".xaml" || ext == ".ps1" || name == "LICENSE") {
            string text = new StreamReader(stream).ReadToEnd();
            if (HasPersonalPathLeak(text, userProfile)) throw new InvalidDataException("Personal path in " + name);
            if (name == "assets/mascots.json") catalog = text;
        }
    }

    void RequireAsset(string relative) {
        if (!entries.Contains("assets/" + relative)) throw new InvalidDataException("Missing asset: " + relative);
    }

    void CheckProfile(object value) {
        var profile = value as Dictionary<string, object>;
        if (profile == null) throw new InvalidDataException("Invalid profile in mascots.json");
        foreach (var field in profile) {
            if (Array.FindIndex(ReferenceFields, key => key.Equals(field.Key, StringComparison.OrdinalIgnoreCase)) < 0) continue;
            string path = field.Value as string;
            if (string.IsNullOrWhiteSpace(path) || !entries.Contains("assets/" + path.Replace('\\', '/')))
                throw new InvalidDataException("Invalid or missing " + field.Key + " in mascots.json: " + path);
        }
    }

    public void CheckMatrix() {
        RequireAsset("mascots.json");
        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(catalog);
        object fallback, models;
        if (data == null || !data.TryGetValue("default", out fallback) || !data.TryGetValue("models", out models))
            throw new InvalidDataException("Expected default and models in mascots.json");
        CheckProfile(fallback);
        var profiles = models as Dictionary<string, object>;
        if (profiles == null || profiles.Count == 0) throw new InvalidDataException("No models in mascots.json");
        foreach (var profile in profiles.Values) CheckProfile(profile);

        foreach (string stem in new[] { "character-sheet", "hydrogen", "carbon", "argon", "neon", "helium" }) {
            RequireAsset(stem + ".png");
            RequireAsset(stem + ".pressed.png");
            if (stem == "neon" || stem == "helium") continue;
            RequireAsset(stem == "character-sheet" ? "character.clip" : stem + ".clip");
            RequireAsset(stem + ".blink.png");
            RequireAsset(stem + ".doze.png");
            RequireAsset(stem + ".low.png");
        }
        RequireAsset("character-sheet.crawler.png");
        RequireAsset("character-sheet.crawler.working.png");

        int pairs = 0;
        const string prefix = "assets/chroma/", pressed = ".pressed.png";
        foreach (string name in entries) {
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.IndexOf('/', prefix.Length) >= 0 ||
                !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
            bool down = name.EndsWith(pressed, StringComparison.OrdinalIgnoreCase);
            string mate = down ? name.Substring(0, name.Length - pressed.Length) + ".png"
                               : name.Substring(0, name.Length - 4) + pressed;
            if (!entries.Contains(mate)) throw new InvalidDataException("Missing chroma asset: " + mate);
            if (!down) pairs++;
        }
        if (pairs < 5) throw new InvalidDataException("Expected at least 5 chroma pairs, found " + pairs);
    }

    internal static void Run() {
        const string profile = @"C:\Users\Audit.User";
        if (!HasPersonalPathLeak(@"file=c:\USERS\audit.user\file", profile) ||
            !HasPersonalPathLeak("C:/Users/Audit.User/file", profile) ||
            !HasPersonalPathLeak(@"C:\\Users\\Audit.User\\file", profile) ||
            HasPersonalPathLeak(@"%USERPROFILE%\file C:\Users\Other\file", profile) ||
            HasPersonalPathLeak("public", ""))
            throw new Exception("Personal path detection failed");

        string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        var assets = new DirectoryInfo(Path.Combine(root, "assets"));
        var audit = new ReleaseAudit();
        foreach (var file in assets.GetFiles("*", SearchOption.AllDirectories)) {
            string name = "assets/" + file.FullName.Substring(assets.FullName.Length + 1).Replace('\\', '/');
            using (var stream = file.OpenRead()) audit.CheckEntry(name, file.Length, stream);
        }
        audit.CheckMatrix();

        // run.ps1 stages only assets beside bin and passes the checkout's scripts/QuotaBuddy.exe.
        string[] args = Environment.GetCommandLineArgs();
        if (!File.Exists(Path.Combine(root, "src/Program.cs")) && args.Length > 1)
            root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(args[1])));
        string manifest = Path.Combine(root, "plugin.json");
        if (File.Exists(manifest) && File.Exists(Path.Combine(root, "src/Program.cs"))) {
            var plugin = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(manifest));
            CheckVersions(root, (string)plugin["version"]);
        }
    }
}
