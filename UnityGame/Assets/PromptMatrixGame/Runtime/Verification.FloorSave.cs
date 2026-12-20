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
            bool priorChecked = false;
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

                string prior = Path.Combine(root, "prior");
                if (Directory.Exists(prior))
                {
                    var saved = demo.OpenManualFloor(999, prior, 4, ServiceMode.Automatic);
                    if (saved.Mode != ServiceMode.Manual || saved.SeatCount != 2 ||
                        saved.Completed != 1 || saved.Generation != 6 || saved.Sales <= 0)
                        throw new InvalidDataException("8D manual save");
                    priorChecked = true;
                }
                var f = demo.OpenManualFloor(2, root, mode: ServiceMode.Manual);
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
            using var multi = new DemoSession();
            if (!multi.Load(Path.Combine(root, "multi", "manifest.json"))) throw new InvalidDataException(multi.Message);
            var defaults = multi.OpenManualFloor(2);
            if (defaults.Mode != ServiceMode.SemiAutomatic || defaults.SeatCount != 2)
                throw new InvalidDataException("Defaults");
            var game = multi.OpenManualFloor(2, root, 4, ServiceMode.Automatic);
            int peak = 0;
            for (int step = 0; !game.Finished; step++)
            {
                if (step > 30 || !game.Run(game.Revision) || !game.Pump())
                    throw new InvalidDataException(game.Error ?? "Automatic step");
                game = multi.OpenManualFloor(999, root);
                if (game.Running || game.SeatCount != 4 || game.Mode != ServiceMode.Automatic ||
                    game.Occupied.Select(v => v.Employee).Distinct().Count() != game.Occupied.Count())
                    throw new InvalidDataException("Automatic reload");
                peak = Math.Max(peak, game.Occupied.Count());
            }
            if (peak != 4 || game.Completed < 4 || game.Sales != game.Visits.Sum(v => v.Score?.Fee ?? 0))
                throw new InvalidDataException($"Automatic ledger peak={peak} completed={game.Completed}");
            File.WriteAllText(Path.Combine(root, "verified.txt"),
                $"Formats 1-4 loaded, format 5 resumed. 8D fixture={priorChecked}. Auto peak={peak} completed={game.Completed} sales={game.Sales}");
        }
    }
}
#endif
