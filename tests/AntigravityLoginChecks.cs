using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NhipPC
{
internal static partial class Checks
{
    // CLI 1.6.1 reports account identity separately from the quota buckets.
    static int AntigravityLoginFixture(string args, string scenario)
    {
        string marker = Store.PathFor("agy-usage-ran");
        if (args == "--version")
        {
            Console.WriteLine("1.6.1");
            return 0;
        }
        if (args == "login --status")
        {
            if (scenario == "agy-out" || (scenario == "agy-expired" && File.Exists(marker)))
                return 1;
            if (scenario == "agy-ambiguous")
                Console.WriteLine("Signed in. Contact help@example.org for assistance.");
            else
            {
                string email = scenario == "agy-switch" && File.Exists(marker) ? "other@example.org" : "viewer@example.org";
                Console.WriteLine("Signed in as " + email + " (Google OAuth).");
            }
            return 0;
        }
        if (args != "usage --json")
            return 2;
        File.WriteAllText(marker, "{}");
        var buckets = new[] {
            new { id = "gemini-weekly", remaining_fraction = 1.0, reset_time = "2030-01-01T00:00:00Z" },
            new { id = "gemini-5h", remaining_fraction = 0.75, reset_time = "2030-01-01T01:00:00Z" }
        };
        var data = new Dictionary<string, object> {
            { "groups", new[] { new { name = "Gemini Models", buckets } } }
        };
        if (scenario == "agy-conflict")
            data["email"] = "different@example.org";
        if (scenario == "agy-team")
            data["plan_tier"] = "enterprise";
        if (scenario == "agy-plan")
            data["plan_tier"] = "Google AI Pro";
        Console.Write(Json.Encode(new { num_turns = 0, command = new { name = "usage", data } }));
        return 0;
    }

    static Reading ReadAntigravityFixture(string scenario)
    {
        File.Delete(Store.PathFor("agy-usage-ran"));
        Environment.SetEnvironmentVariable("QUOTAPEEK_TEST_AUTH", scenario);
        return CliUsage.Read("antigravity");
    }

    static void AntigravityLoginChecks()
    {
        var r = ReadAntigravityFixture("agy-ok");
        Check(ReadResult.From("antigravity", r, Fmt.Now).Phase == Phase.Live &&
              r.AccountKey == AccountScope.Key("antigravity", "email", "viewer@example.org") &&
              !Json.Encode(r).Contains("viewer@example.org"),
              "Antigravity binds quota-only JSON to the same verified login on both sides of the read");
        Check(r.Windows.Count == 2 && r.Windows.Single(w => w.Key == "gemini-weekly").Used == 0 &&
              r.Windows.Single(w => w.Key == "gemini-5h").Used == 25 &&
              r.Windows.Single(w => w.Key == "gemini-5h").Reset == 1893459600,
              "Live-format Gemini quotas keep both periods, remaining percentages and UTC resets");
        var p = new Preferences {
            ShowPc = false, TrayStyle = "ring",
            TrayItems = new List<string> { "ai/antigravity/gemini-5h", "ai/antigravity/gemini-weekly" }
        };
        foreach (string id in Catalog.Providers)
            p.Enabled[id] = id == "antigravity";
        using (var hub = new UsageHub(p, action => action()))
        {
            hub.Complete("antigravity", ReadResult.From("antigravity", r, Fmt.Now));
            Check(hub["antigravity"].Fresh && !r.HasReportedPlan && AccountScope.Load("antigravity") == null &&
                  AccountScope.From(r).Last() == null, "A missing plan permits a live reading only, never a cross-plan cache");
            var choices = DisplayData.Choices(new HardwareFrame(), id => hub[id]);
            var ring = DisplayData.TrayIcons(p, choices).Single();
            Check(ring.Ring && ring.Bars[0].Number == "75" && ring.Bars[1].Number == "100" && !ring.Stale,
                  "The Gemini ring shows the five-hour remainder inside and the weekly remainder outside");
            var rows = DisplayData.Rows(p, choices, id => hub[id], false);
            Check(rows.Any(row => row.Label == "Gemini · 5 giờ" && row.Value == "Còn lại 75%") &&
                  rows.Any(row => row.Label == "Gemini · Tuần" && row.Value == "Còn lại 100%"),
                  "The dashboard shows both Gemini buckets from a verified login");
        }
        Check(ReadAntigravityFixture("agy-plan").Plan == "Google AI Pro",
              "A plan reported by Antigravity remains available");
        foreach (string scenario in new[] { "agy-switch", "agy-expired", "agy-conflict", "agy-team", "agy-out", "agy-ambiguous" })
        {
            var invalid = ReadAntigravityFixture(scenario);
            Check(invalid.Windows.Count == 0 && ReadResult.From("antigravity", invalid, Fmt.Now).Phase != Phase.Live,
                  "Antigravity suppresses unverifiable quota on " + scenario);
            if (scenario == "agy-out" || scenario == "agy-ambiguous")
                Check(!File.Exists(Store.PathFor("agy-usage-ran")), "Skip usage before a verified login on " + scenario);
        }
    }
}
}
