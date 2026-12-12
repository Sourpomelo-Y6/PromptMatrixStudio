using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PromptMatrixGame
{
    [Serializable] internal class PreviewSuite { public PreviewFixture[] packages; }
    [Serializable] internal class PreviewFixture { public string folder, mode; public int scene_count; public PreviewRow[] rows; }
    [Serializable] internal class PreviewRow : Cell
    {
        public bool is_player;
        public int variant_index, width, height;
        public string candidate_id, image_sha256;
        public PreviewText[] lines;
    }
    [Serializable] internal class PreviewText { public string speaker, text; }
    [Serializable] internal class PreviewReport
    {
        public bool allPassed;
        public int comparisons;
        public string error;
        public string[] modes;
    }

    public static partial class Verification
    {
        internal static PreviewSuite ReadPreviewSuite(string root) => JsonUtility.FromJson<PreviewSuite>(
            File.ReadAllText(PackageReader.Resolve(Path.Combine(root, "preview-wpf-oracle.json"))));

        public static void RunPreview(string root, string reportPath)
        {
            var report = new PreviewReport();
            var modes = new List<string>();
            try
            {
                Check(Application.isEditor || Debug.isDebugBuild, "Editor or development build required.");
                var suite = ReadPreviewSuite(root);
                Check(suite.packages.Length == 2, "Expected both version 3 scopes.");
                using var preview = new PackagePreview();
                foreach (var fixture in suite.packages)
                {
                    var path = PackageReader.Resolve(Path.Combine(root, fixture.folder, "manifest.json"));
                    var package = PackageReader.Load(path);
                    Check(package.schema_version == PackageReader.PreviewVersion && package.scope.mode == fixture.mode
                        && package.scenes.Length == fixture.scene_count, fixture.folder + ": wrong scope or cell count");
                    preview.Open(package, path);
                    foreach (var expected in fixture.rows)
                    {
                        var interaction = preview.Interactions.Single(type => type.interaction_type_id == expected.interaction_type_id);
                        preview.SelectCell(preview.Employees.Single(employee => employee.character_id == expected.character_id), interaction,
                            interaction.actions.Single(action => action.id == expected.action_id), interaction.reactions.Single(reaction => reaction.id == expected.reaction_id));
                        preview.SelectVariant(expected.variant_index);
                        preview.IsPlayer = expected.is_player;
                        var lines = preview.Lines().ToArray();
                        Check(preview.Cell.Identity == expected.Identity && preview.Variant.id == expected.candidate_id
                            && preview.Image != null && preview.Image.width == expected.width && preview.Image.height == expected.height
                            && Hash(preview.ImagePath).Equals(expected.image_sha256, StringComparison.OrdinalIgnoreCase)
                            && lines.SequenceEqual(expected.lines.Select(line => (line.speaker, line.text))),
                            fixture.folder + ": preview differs from WPF for " + expected.Key);
                        report.comparisons++;
                    }
                    Check(fixture.rows.Length == package.scenes.Sum(scene => scene.variants.Length * 2), "Preview oracle omitted a cell, variant or role.");
                    modes.Add(fixture.mode);

                    package.scenes = package.scenes.Skip(1).ToArray();
                    package.scope.cells = package.scope.cells.Where(cell => package.scenes.Any(scene => scene.Identity == cell.Identity)).ToArray();
                    var rejected = false;
                    try { PackageReader.Validate(package); }
                    catch (InvalidDataException ex) when (ex.Message.Contains("全有効セル")) { rejected = true; }
                    Check(rejected, fixture.folder + ": accepted missing cell despite complete scope");
                }
                Check(modes.Contains(PackageReader.InteractionScope) && modes.Contains(PackageReader.AllScope), "One version 3 scope was not verified.");
                report.allPassed = true;
            }
            catch (Exception ex) { report.error = ex.ToString(); throw; }
            finally
            {
                report.modes = modes.ToArray();
                File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(report, true));
            }
        }
    }
}
