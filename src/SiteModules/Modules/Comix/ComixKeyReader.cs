using System.Text.Json;
using Jint;
using Jint.Runtime;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     Reads Comix's API key out of its <c>secure</c> module by running the module in Jint. Follows the
///     <c>SecureKey</c> of keiyoushi's Comix extension (Apache-2.0), which runs it in a WebView instead.
/// </summary>
/// <remarks>
///     The module is obfuscated into a small virtual machine that keeps its state on a global object; the key ends up
///     as a property of that object, with a string <c>kid</c> and a <c>material()</c> returning 1088 bytes. The module
///     reads a few browser globals, so plain stand-ins for them are set up first; it fails on some browser API once
///     the key exists, which is ignored. It runs sandboxed (no CLR access) with time, memory and recursion limits,
///     since it comes from the site.
/// </remarks>
public static class ComixKeyReader
{
    private const string BrowserStandIns = """
        globalThis.window = globalThis;
        globalThis.self = globalThis;
        globalThis.location = { href: __origin + '/', origin: __origin, protocol: 'https:', host: __host,
            hostname: __host, pathname: '/', search: '', hash: '' };
        globalThis.navigator = { appCodeName: 'Mozilla', userAgent: __userAgent, language: 'en-US',
            languages: ['en-US'], platform: 'Win32', webdriver: false };
        globalThis.document = { cookie: '', referrer: '', location: globalThis.location };
        const storage = new Map();
        globalThis.localStorage = {
            getItem: k => storage.has(k) ? storage.get(k) : null,
            setItem: (k, v) => storage.set(k, String(v)),
            removeItem: k => storage.delete(k),
        };
        globalThis.setTimeout = () => 0;
        globalThis.clearTimeout = () => {};
        """;

    private const string FindKey = """
        (() => {
            for (const name of Object.getOwnPropertyNames(globalThis)) {
                let holder;
                try { holder = globalThis[name]; } catch (e) { continue; }
                if (!holder || typeof holder !== 'object') continue;
                const proto = Object.getPrototypeOf(holder);
                if (proto !== null && proto !== Object.prototype) continue;
                for (const key of Object.getOwnPropertyNames(holder)) {
                    let value;
                    try { value = holder[key]; } catch (e) { continue; }
                    if (!value || typeof value !== 'object' || typeof value.kid !== 'string' || typeof value.material !== 'function') continue;
                    const material = value.material();
                    if (material && material.length === 1088) return value.kid + ',' + Array.from(material).join(',');
                }
            }
            return null;
        })()
        """;

    /// <summary>The key in a <c>secure</c> module, or null when it has none.</summary>
    /// <param name="source">The module's source.</param>
    /// <param name="origin">The site the module believes it runs on, e.g. <c>https://comix.to</c>.</param>
    /// <param name="userAgent">What <c>navigator.userAgent</c> says.</param>
    /// <exception cref="Acornima.ParseErrorException">The module isn't valid JavaScript.</exception>
    public static ComixSiteKey? Read(string source, string origin, string userAgent)
    {
        using var engine = new Engine(options => options.TimeoutInterval(TimeSpan.FromSeconds(30))
                                                        .LimitMemory(512_000_000)
                                                        .LimitRecursion(2048));
        engine.SetValue("__origin", origin)
              .SetValue("__host", new Uri(origin).Host)
              .SetValue("__userAgent", userAgent);
        engine.Execute(BrowserStandIns);
        engine.Modules.Add("secure", source);
        try
        {
            engine.Modules.Import("secure");
        }
        catch (Exception e) when (e is JintException or TimeoutException)
        {
            // The key is set up before the module trips over a browser API the stand-ins don't cover
        }

        var result = engine.Evaluate(FindKey);
        if (!result.IsString())
        {
            return null;
        }

        var parts = result.AsString().Split(',');
        return ComixSiteKey.FromMaterial(parts[0], parts[1..].Select(b => (byte)int.Parse(b)).ToArray());
    }
}
