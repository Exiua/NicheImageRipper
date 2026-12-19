using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using NicheImageRipper.Sdk.Common.ExtensionMethods;
using NicheImageRipper.Sdk.Utility;
using Serilog;

namespace NicheImageRipper.SiteModules.Modules.IframeMediaDelivery;

/// <summary>
///    Class for downloading videos from BunnyVideo CDN with DRM protection. This is a C# port of the Python script:
///     https://github.com/MaZED-UP/bunny-cdn-drm-video-dl/blob/main/b-cdn-drm-vod-dl.py
/// </summary>
public partial class BunnyVideoDrm
{
    private static readonly ILogger Logger = Log.ForContext<BunnyVideoDrm>();
    private static readonly HttpClient Session = new();
    private static readonly Random Random = new();

    private static readonly Dictionary<string, string> UserAgent = new()
    {
        ["sec-ch-ua"] = """
                        "Google Chrome";v="107", "Chromium";v="107", "Not=A?Brand";v="24"
                        """,
        ["sec-ch-ua-mobile"] = "?0",
        ["sec-ch-ua-platform"] = """
                                 "Linux"
                                 """,
        ["user-agent"] =
            "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/107.0.0.0 Safari/537.36"
    };

    static BunnyVideoDrm()
    {
        foreach (var (key, value) in UserAgent)
        {
            Session.DefaultRequestHeaders.Add(key, value);
        }
    }

    public string Referer { get; set; }
    public string EmbedUrl { get; set; }
    public string Guid { get; set; }

    public Dictionary<string, Dictionary<string, string>> Headers { get; set; } = new()
    {
        ["embed"] = new Dictionary<string, string>
        {
            ["authority"] = "iframe.mediadelivery.net",
            ["accept"] = "*/*",
            ["accept-language"] = "en-US,en;q=0.9",
            ["cache-control"] = "no-cache",
            ["pragma"] = "no-cache",
            //["referer"] = Referer
            ["sec-fetch-dest"] = "iframe",
            ["sec-fetch-mode"] = "navigate",
            ["sec-fetch-site"] = "cross-site",
            ["upgrade-insecure-requests"] = "1"
        },
        ["ping|activate"] = new Dictionary<string, string>
        {
            ["accept"] = "*/*",
            ["accept-language"] = "en-US,en;q=0.9",
            ["cache-control"] = "no-cache",
            ["origin"] = "https://iframe.mediadelivery.net",
            ["pragma"] = "no-cache",
            ["referer"] = "https://iframe.mediadelivery.net/",
            ["sec-fetch-dest"] = "empty",
            ["sec-fetch-mode"] = "cors",
            ["sec-fetch-site"] = "same-site"
        },
        ["playlist"] = new Dictionary<string, string>
        {
            ["authority"] = "iframe.mediadelivery.net",
            ["accept"] = "*/*",
            ["accept-language"] = "en-US,en;q=0.9",
            ["cache-control"] = "no-cache",
            ["pragma"] = "no-cache",
            //["referer"] = embed_url,
            ["sec-fetch-dest"] = "empty",
            ["sec-fetch-mode"] = "cors",
            ["sec-fetch-site"] = "same-origin"
        }
    };

    public string ServerId { get; set; }
    public string ContextId { get; set; }
    public string Secret { get; set; }
    public string Filename { get; set; }
    public string Path { get; set; }

    public BunnyVideoDrm(string referer = "https://127.0.0.1/", string embedUrl = "", string name = "",
        string path = "")
    {
        Referer = !string.IsNullOrEmpty(referer) ? referer : throw new Exception();
        EmbedUrl = !string.IsNullOrEmpty(embedUrl) ? embedUrl : throw new Exception();
        Guid = new Uri(embedUrl).AbsolutePath.Split('/')[^1];
        Headers["embed"]["referer"] = Referer;
        Headers["playlist"]["referer"] = EmbedUrl;
        var requestMessage = Headers["embed"].ToRequest(HttpMethod.Get, EmbedUrl);
        var embedResponse = Session.Send(requestMessage);
        var embedPage = ReadBody(embedResponse);
        var match = ServerIdRegex().Match(embedPage);
        if (match.Success)
        {
            ServerId = match.Groups[1].Value;
        }
        else
        {
            throw new Exception();
        }

        Headers["ping|activate"].Add("authority", $"video-{ServerId}.mediadelivery.net");
        var search = ContextIdAndSecretRegex().Match(embedPage);
        ContextId = search.Groups[1].Value;
        Secret = search.Groups[2].Value;
        if (!string.IsNullOrEmpty(name))
        {
            Filename = $"{name}.mp4";
        }
        else
        {
            var fileUnescaped = FileUnescapedRegex().Match(embedPage).Groups[1].Value;
            var fileEscaped = HttpUtility.HtmlDecode(fileUnescaped);
            Filename = FilenameRegex().Replace(fileEscaped, ".mp4");
            if (!Filename.EndsWith(".mp4"))
            {
                Filename += ".mp4";
            }
        }

        Path = !string.IsNullOrEmpty(path) ? path : "~/Videos/Bunny CDN/";
    }

    private string PrepareDl()
    {
        Ping(time: 0, paused: "true", resolution: "0");
        Activate();
        var resolution = MainPlaylist();
        VideoPlaylist(resolution);
        for (var i = 0; i < 29; i += 4) // first 28 seconds, arbitrary
        {
            Ping(time: i + (int)Math.Round(Random.NextDouble(), 6), paused: "false",
                resolution: resolution.Split('x')[^1]);
        }

        //Session.Dispose();
        return resolution;
    }

    private void Ping(int time, string paused, string resolution)
    {
        var md5Hash = Convert.ToHexStringLower(
            MD5.HashData(Encoding.UTF8.GetBytes($"{Secret}_{ContextId}_{time}_{paused}_{resolution}")));
        var parameters = new Dictionary<string, string>
        {
            ["hash"] = md5Hash,
            ["time"] = time.ToString(),
            ["paused"] = paused,
            ["chosen_res"] = resolution
        };
        var requestUrl =
            WithQuery($"https://video-{ServerId}.mediadelivery.net/.drm/{ContextId}/ping", parameters);
        var requestMessage = Headers["ping|activate"].ToRequest(HttpMethod.Get, requestUrl);
        Session.Send(requestMessage);
    }

    private void Activate()
    {
        var requestUrl = $"https://video-{ServerId}.mediadelivery.net/.drm/{ContextId}/activate";
        var requestMessage = Headers["ping|activate"].ToRequest(HttpMethod.Get, requestUrl);
        Session.Send(requestMessage);
    }

    private string MainPlaylist()
    {
        var parameters = new Dictionary<string, string>
        {
            ["contextId"] = ContextId,
            ["secret"] = Secret
        };
        var requestUrl = WithQuery($"https://iframe.mediadelivery.net/{Guid}/playlist.drm", parameters);
        var requestMessage = Headers["playlist"].ToRequest(HttpMethod.Get, requestUrl);
        var response = Session.Send(requestMessage);
        var resolutions = ResolutionRegex().Matches(ReadBody(response));
        if (resolutions.Count == 0)
        {
            throw new Exception("No resolutions found");
        }

        // highest resolution, 0 for lowest
        return resolutions[^1].Groups[1].Value;
    }

    private void VideoPlaylist(string resolution)
    {
        var parameters = new Dictionary<string, string>
        {
            ["contextId"] = ContextId
        };
        var requestUrl = WithQuery($"https://iframe.mediadelivery.net/{Guid}/{resolution}/video.drm", parameters);
        var requestMessage = Headers["playlist"].ToRequest(HttpMethod.Get, requestUrl);
        Session.Send(requestMessage);
    }

    public async Task Download(CancellationToken cancellationToken = default)
    {
        var resolution = PrepareDl();
        string[] url =
            [$"https://iframe.mediadelivery.net/{Guid}/{resolution}/video.drm?contextId={ContextId}"];
        await DownloadVideoAsync(url[0], cancellationToken);
    }

    private async Task DownloadVideoAsync(string url, CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "yt-dlp", // Ensure yt-dlp is accessible in the system's PATH or specify the full path to the executable
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        var arguments = new List<string>(await YtDlpRunner.FfmpegLocationArgsAsync(cancellationToken));
        arguments.AddRange(BuildArguments(url));
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process();
        process.StartInfo = startInfo;
        // Asynchronously read the standard output of the spawned process. 
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is not null)
            {
                Logger.Debug("{Output:l}", args.Data);
            }
        };
        
        process.Start();
        process.BeginOutputReadLine();
        
        await process.WaitForExitAsync(cancellationToken);
    }

    private List<string> BuildArguments(string url) =>
    [
        "--add-headers", $"Referer:{EmbedUrl}",
        "--add-headers", $"User-Agent:{UserAgent["user-agent"]}",
        "--concurrent-fragments", "10", "--no-check-certificates",
        "--output", Filename,
        "--restrict-filenames", "--windows-filenames", "--no-part",
        "--paths", Path, "--paths", $"temp:.{Filename}/",
        "--retries", "infinite", "--extractor-retries", "infinite", "--fragment-retries", "infinite",
        "--no-skip-unavailable-fragments", "--no-warnings",
        url,
    ];

    [GeneratedRegex(@"https://video-(.*?)\.mediadelivery\.net")]
    private static partial Regex ServerIdRegex();

    /// <summary>Reads a response body without blocking on a task (the requests here are synchronous).</summary>
    private static string ReadBody(HttpResponseMessage response)
    {
        using var reader = new StreamReader(response.Content.ReadAsStream());
        return reader.ReadToEnd();
    }

    /// <summary>Returns <paramref name="url"/> with <paramref name="parameters"/> set in its query string.</summary>
    private static string WithQuery(string url, Dictionary<string, string> parameters)
    {
        var uriBuilder = new UriBuilder(url);
        var query = HttpUtility.ParseQueryString(uriBuilder.Query);
        foreach (var (key, value) in parameters)
        {
            query[key] = value;
        }

        uriBuilder.Query = query.ToString();
        return uriBuilder.ToString();
    }

    [GeneratedRegex(@"contextId=(.*?)&secret=(.*?)""")]
    private static partial Regex ContextIdAndSecretRegex();

    [GeneratedRegex(@"og:title"" content=""(.*?)""")]
    private static partial Regex FileUnescapedRegex();

    [GeneratedRegex(@"\.[^.]*$.*")]
    private static partial Regex FilenameRegex();

    [GeneratedRegex(@"\s*(.*?)\s*/video\.drm")]
    private static partial Regex ResolutionRegex();
}