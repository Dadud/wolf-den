using System.Text.RegularExpressions;
using GamesOnWhales;
using Tomlyn;
using Tomlyn.Model;
using WolfLeash.Extensions;

namespace WolfLeash.Components.Classes;

public partial class DefaultAppLoader
{
    private const string ConfigBaseAddress =
        "https://raw.githubusercontent.com/games-on-whales/gow/refs/heads/master/apps/{0}/assets/wolf.config.toml";
    
    private static readonly string[] DefaultApps = [
        "es-de", "firefox", "heroic-games-launcher",
        "kodi", "lutris", "pegasus",
        "prismlauncher", "retroarch", "steam",
        "xfce",
        // Media apps. These may require the user to sign in to an account at
        // runtime, but their gow presets import cleanly all the same.
        "plex", "emby", "youtube"
    ];

    private static string? _defaultRenderDevice;
    private static string DefaultRenderDevice => _defaultRenderDevice ??= GetDefaultRenderDevice();
    
    private readonly HttpClient _httpClient;
    
    public DefaultAppLoader()
    {
        _httpClient = new HttpClient();
    }

    public Task<List<GamesOnWhales.App>> GetApps() => GetApps(CancellationToken.None);
    public async Task<List<GamesOnWhales.App>> GetApps(CancellationToken cancellationToken)
    {
        var apps = new List<GamesOnWhales.App>();
        foreach (var appName in DefaultApps)
        {
            if(await GetApp(appName, cancellationToken) is { } app)
                apps.Add(app);
        }
        return apps;
    }
    
    public Task<string> GetAppConfigAsync(string appName) => GetAppConfigAsync(appName, CancellationToken.None);
    public async Task<string> GetAppConfigAsync(string appName, CancellationToken cancellationToken)
    {
        try
        {
            var url = string.Format(ConfigBaseAddress, appName);
            var response = await _httpClient.GetAsync(url, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return body;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return "";
        }
    }

    public Task<GamesOnWhales.App?> GetApp(string appName) => GetApp(appName, CancellationToken.None);
    public async Task<GamesOnWhales.App?> GetApp(string appName, CancellationToken cancellationToken)
    {
        var cfg = await GetAppConfigAsync(appName, cancellationToken);
        if (string.IsNullOrEmpty(cfg)) return null;

        TomlTable root;
        try
        {
            root = Toml.ToModel(cfg);
        }
        catch (Exception e)
        {
            Console.WriteLine($"Failed to parse preset '{appName}': {e.Message}");
            return null;
        }

        if (root["apps"] is not TomlTableArray { Count: > 0 } appsArray)
            return null;

        var model = appsArray[0];
        if (model["runner"] is not TomlTable runner)
            return null;

        var app = new GamesOnWhales.App()
        {
            Id = Guid.NewGuid().ToBase64(),
            Title = GetString(model, "title") ?? appName,
            Icon_png_path = GetString(model, "icon_png_path") ?? "",
            Start_audio_server = true,
            Start_virtual_compositor = true,
            // Pass through optional fields if the preset declares them, otherwise
            // keep the previous safe defaults.
            Support_hdr = GetBool(model, "support_hdr") ?? false,
            H264_gst_pipeline = GetString(model, "h264_gst_pipeline") ?? "",
            Hevc_gst_pipeline = GetString(model, "hevc_gst_pipeline") ?? "",
            Av1_gst_pipeline = GetString(model, "av1_gst_pipeline") ?? "",
            Opus_gst_pipeline = GetString(model, "opus_gst_pipeline") ?? "",
            Render_node = DefaultRenderDevice,
            
            Runner = new Wolf__config__AppDocker__tagged()
            {
                Name = GetString(runner, "name") ?? "",
                Image = GetString(runner, "image") ?? "",
                Base_create_json = GetString(runner, "base_create_json") ?? "",
                Devices = GetStringList(runner, "devices"),
                Env = GetStringList(runner, "env"),
                Mounts = GetStringList(runner, "mounts"),
                Ports = GetStringList(runner, "ports"),
                Type = GetString(runner, "type") ?? "docker"
            }
        };
        return app;
    }

    private static string? GetString(TomlTable table, string key)
        => table.TryGetValue(key, out var value) && value is string s ? s : null;

    private static bool? GetBool(TomlTable table, string key)
        => table.TryGetValue(key, out var value) && value is bool b ? b : null;

    // Returns an empty list when the key is missing or not an array, so presets
    // that omit devices/env/mounts/ports no longer throw.
    private static List<string> GetStringList(TomlTable table, string key)
    {
        if (!table.TryGetValue(key, out var value) || value is not TomlArray array)
            return [];

        return array
            .Where(t => t is not null)
            .Select(t => t!.ToString() ?? "")
            .ToList();
    }

    private static string GetDefaultRenderDevice()
    {
        if (!Path.Exists("/dev/dri/"))
        {
            return "/dev/dri/renderD128";
        }

        var renderDevices = Directory.GetFiles("/dev/dri/")
            .Where(f => RendererRegex().IsMatch(f))
            .ToList();

        return renderDevices.Count > 0 ? renderDevices[0] : "/dev/dri/renderD128";
    }
    
    [GeneratedRegex(".*?/renderD[0-9]+")]
    private static partial Regex RendererRegex();
}