#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame
{
    public static class FloorSaveVerification
    {
        public static void Verify()
        {
            string name = Environment.GetEnvironmentVariable("PROMPT_MATRIX_FLOOR_RUN");
            if (!Guid.TryParseExact(name, "N", out _)) throw new InvalidOperationException();
            string root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../../TestResults/8D-" + name));
            int[] totals = { 1100, 500, 780, 80 };
            for (int version = 1; version <= 4; version++)
            {
                using var demo = new DemoSession();
                if (!demo.Load(Path.Combine(root, version.ToString(), "manifest.json")))
                    throw new InvalidDataException(demo.Message);
                int sales;
                if (version <= 2)
                    sales = new SingleSeatService(demo, new ServiceSaveStore(demo, root)).Sales;
                else
                {
                    using var old = new SingleSeatServiceV2(demo, root);
                    sales = old.Sales;
                }
                if (sales != totals[version - 1]) throw new InvalidDataException("Legacy sales " + version);
                if (version != 4) continue;

                var f = demo.OpenManualFloor(2, root);
                if (!f.Advance(0)) throw new InvalidDataException(f.Error);
                var id = f.Queue.First().Id;
                if (!f.Seat(f.Revision, id, 1, "staff", "A") ||
                    !f.Reserve(f.Revision, id, NormalPlayRulesV2.Match) || !f.Advance(f.Revision))
                    throw new InvalidDataException(f.Error ?? "Seat");
                f = demo.OpenManualFloor(999, root);
                if (f.Occupied.Single().Phase != PlayPhaseV3.Unread || !f.Read(f.Revision, id) ||
                    !f.ConfirmEnd(f.Revision, id) || f.Settle(f.Revision, id) == null)
                    throw new InvalidDataException(f.Error ?? "Resume");
                var reopened = demo.OpenManualFloor(999, root);
                using var legacy = new SingleSeatServiceV2(demo, root);
                if (legacy.Sales != 80 || reopened.Completed != 1 || reopened.Sales != f.Sales ||
                    reopened.Settle(0, id)?.Paid != f.Sales || reopened.Generation != f.Generation)
                    throw new InvalidDataException("Ledger");
            }
            File.WriteAllText(Path.Combine(root, "verified.txt"), "Formats 1-4 loaded and format 5 resumed");
        }
    }
}
#endif
