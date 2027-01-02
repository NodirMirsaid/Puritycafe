using System;
using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using MK.Play;

namespace MK.Web
{
    /// <summary>
    /// JS exports of the play host (17 §9.2): Init, Advance, Submit, Query, Forecast, Save, Load, Configure. Every method
    /// returns JSON; a failure returns <c>{"ok":false,"error":...}</c> instead of throwing into JS.
    /// </summary>
    public static partial class SimHost
    {
        private const string ContentRoot = "/mk/content";
        private const string BalanceRoot = "/mk/balance";
        private static Session? _session;
        private static bool _unpacked;

        /// <summary>
        /// Creates a game: unpacks the bundle <c>{relativePath: text}</c> (content/…, balance/…) once into the in-memory file
        /// system, then builds the world with the seed, mode (<c>chronicle</c>/<c>free</c>) and difficulty
        /// (<c>chronicler</c>/<c>warlord</c>). Returns the static data and the first state.
        /// </summary>
        [JSExport]
        public static string Init(string bundleJson, string pack, string seed, string mode, string difficulty)
        {
            try
            {
                Unpack(bundleJson);
                var options = new GameOptions
                {
                    Pack = string.IsNullOrEmpty(pack) ? "bi-867" : pack,
                    Seed = ulong.TryParse(seed, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ulong s) ? s : 867UL,
                    Mode = mode == "free" ? "free" : "chronicle",
                    Difficulty = difficulty == "warlord" ? "warlord" : "chronicler",
                };
                _session = Session.Create(ContentRoot, BalanceRoot, options);
                return "{\"ok\":true,\"static\":" + _session.Query("static", "{}") + ",\"state\":" + _session.State() + "}";
            }
            catch (Exception ex)
            {
                return Error(ex);
            }
        }

        /// <summary>Simulates up to <paramref name="days"/> days; stops on the first day with a pausing event.</summary>
        [JSExport]
        public static string Advance(int days) => Guard(() => S.Advance(days));

        /// <summary>Queues a command JSON (applied on the next day) or refuses it with a reason.</summary>
        [JSExport]
        public static string Submit(string commandJson) => Guard(() => S.Submit(commandJson));

        /// <summary>A sheet view (county, army, war, character, treasury, realm, chronicle, …).</summary>
        [JSExport]
        public static string Query(string view, string argsJson) => Guard(() => S.Query(view, argsJson));

        /// <summary>A forecast (battle, siege, danegeld).</summary>
        [JSExport]
        public static string Forecast(string kind, string argsJson) => Guard(() => S.Forecast(kind, argsJson));

        /// <summary>The save JSON (options + command journal + date and hash).</summary>
        [JSExport]
        public static string Save() => Guard(() => S.Save());

        /// <summary>Loads a save by replaying its journal (needs the bundle from an earlier Init in this worker).</summary>
        [JSExport]
        public static string Load(string bundleJson, string saveJson)
        {
            try
            {
                Unpack(bundleJson);
                _session = Session.Load(ContentRoot, BalanceRoot, saveJson, out bool ok);
                // 19 §11.2: a save of the old war rules is replayed by the new ones; the shell shows the honest notice.
                string old = _session.LoadedOldRules ? ",\"oldRules\":true,\"warning\":\"" + _session.LoadedOldRulesWarning + "\"" : ",\"oldRules\":false";
                return "{\"ok\":true,\"hashMatches\":" + (ok ? "true" : "false") + old + ",\"static\":" + _session.Query("static", "{}") + ",\"state\":" + _session.State() + "}";
            }
            catch (Exception ex)
            {
                return Error(ex);
            }
        }

        /// <summary>Autopause modes (S18).</summary>
        [JSExport]
        public static string Configure(string settingsJson) => Guard(() => S.Configure(settingsJson));

        private static Session S => _session ?? throw new InvalidOperationException("no game: call Init first");

        private static string Guard(Func<string> f)
        {
            try
            {
                return f();
            }
            catch (Exception ex)
            {
                return Error(ex);
            }
        }

        private static string Error(Exception ex)
        {
            var sb = new StringBuilder("{\"ok\":false,\"error\":");
            sb.Append(JsonSerializer.Serialize(ex.GetType().Name + ": " + ex.Message, SimHostJson.Default.String));
            sb.Append(",\"stack\":");
            sb.Append(JsonSerializer.Serialize(ex.StackTrace ?? string.Empty, SimHostJson.Default.String));
            sb.Append('}');
            return sb.ToString();
        }

        private static void Unpack(string bundleJson)
        {
            if (_unpacked || string.IsNullOrEmpty(bundleJson))
            {
                return;
            }

            using JsonDocument doc = JsonDocument.Parse(bundleJson);
            foreach (JsonProperty p in doc.RootElement.EnumerateObject())
            {
                string path = "/mk/" + p.Name.TrimStart('/');
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(path, p.Value.GetString() ?? string.Empty);
            }

            _unpacked = true;
        }
    }

    /// <summary>Source-generated JSON metadata for error strings (no reflection).</summary>
    [System.Text.Json.Serialization.JsonSerializable(typeof(string))]
    internal sealed partial class SimHostJson : System.Text.Json.Serialization.JsonSerializerContext
    {
    }
}
