using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private readonly PackagePreview preview = new PackagePreview();

        private void RenderPreview()
        {
            RowText(choices, "従業員", 23);
            foreach (var employee in preview.Employees)
                RowButton(choices, employee.name,
                    () => preview.SelectCell(employee, preview.Interaction, preview.Action, preview.Reaction), true,
                    employee == preview.Employee, "Employee:" + employee.character_id);

            RowText(choices, "交流", 23);
            foreach (var interaction in preview.Interactions)
                RowButton(choices, interaction.name, () =>
                {
                    if (interaction != preview.Interaction)
                        preview.SelectCell(preview.Employee, interaction, interaction.actions[0], interaction.reactions[0]);
                }, true, interaction == preview.Interaction, "Interaction:" + interaction.interaction_type_id);

            RowText(choices, "行動", 23);
            foreach (var action in preview.Interaction.actions)
                RowButton(choices, action.name,
                    () => preview.SelectCell(preview.Employee, preview.Interaction, action, preview.Reaction), true,
                    action == preview.Action, "Action:" + action.id);

            RowText(choices, "反応", 23);
            foreach (var reaction in preview.Interaction.reactions)
                RowButton(choices, reaction.name,
                    () => preview.SelectCell(preview.Employee, preview.Interaction, preview.Action, reaction), true,
                    reaction == preview.Reaction, "Reaction:" + reaction.id);

            RowText(result, $"{preview.Employee.name}／{preview.Interaction.name}／{preview.Action.name} × {preview.Reaction.name}", 22);
            var options = Rect("PreviewOptions", result, 0, 0, 884, 40);
            options.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            Button(Rect("Role:customer", options, 0, 0, 108, 40), "客", () => preview.IsPlayer = false, true, !preview.IsPlayer);
            Button(Rect("Role:player", options, 116, 0, 108, 40), "プレイヤー", () => preview.IsPlayer = true, true, preview.IsPlayer);
            var variants = preview.Cell?.variants.Length ?? 0;
            for (var index = 0; index < variants; index++)
            {
                var choice = index;
                Button(Rect("Variant:" + choice, options, 256 + choice * 102, 0, 94, 40), $"{choice + 1}案目",
                    () => preview.SelectVariant(choice), true, choice == preview.VariantIndex);
            }
            if (preview.Image != null)
            {
                RenderImage(preview.Image);
                foreach (var line in preview.Lines())
                {
                    RowText(result, line.Speaker, 21, "PreviewSpeaker");
                    RowText(result, line.Text, 18, "PreviewLine");
                }
            }
            else RowText(result, preview.Message);
        }

        private void RenderImage(Texture2D texture)
        {
            var container = Rect("Image", result, 0, 0, 884, 330);
            container.gameObject.AddComponent<LayoutElement>().preferredHeight = 330;
            var image = Rect("AspectImage", container, 0, 0, 330, 330);
            image.anchorMin = image.anchorMax = image.pivot = new Vector2(0.5f, 0.5f);
            image.anchoredPosition = Vector2.zero;
            image.gameObject.AddComponent<RawImage>().texture = texture;
            var aspect = image.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = (float)texture.width / texture.height;
        }

        private void VerifyPreviewButtons(string root, string reportPath)
        {
            var checks = new List<string>();
            void Check(bool valid, string description)
            {
                if (!valid) throw new InvalidOperationException(description);
                checks.Add(description);
            }
            void Click(Button button) => button.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left });
            void Select(string name) => Click(transformCanvas.GetComponentsInChildren<Button>().Single(button => button.name == name));

            var suite = Verification.ReadPreviewSuite(root);
            foreach (var fixture in suite.packages)
            {
                manifest.text = Path.Combine(root, fixture.folder, "manifest.json");
                Click(loadButton);
                Check(preview.HasPackage && !session.HasPackage && !serviceMode && title.text.Contains("収録素材の確認"),
                    fixture.folder + " opens only asset preview");
                Check(!transformCanvas.GetComponentsInChildren<Button>().Any(button =>
                    new[] { "開始", "1席営業へ" }.Contains(button.GetComponentInChildren<Text>().text)),
                    fixture.folder + " exposes no play or service button");
                foreach (var expected in new[] { fixture.rows.First(row => row.variant_index == 2 && row.is_player), fixture.rows.Last() })
                {
                    Select("Employee:" + expected.character_id);
                    Select("Interaction:" + expected.interaction_type_id);
                    Select("Action:" + expected.action_id);
                    Select("Reaction:" + expected.reaction_id);
                    Select("Variant:" + expected.variant_index);
                    Select(expected.is_player ? "Role:player" : "Role:customer");
                    var text = result.GetComponentsInChildren<Text>();
                    var speakers = text.Where(label => label.name == "PreviewSpeaker").Select(label => label.text);
                    var lines = text.Where(label => label.name == "PreviewLine").Select(label => label.text);
                    var image = result.GetComponentsInChildren<RawImage>().Single().texture;
                    Check(preview.Cell.Identity == expected.Identity && preview.Variant.id == expected.candidate_id
                        && image == preview.Image && image.width == expected.width && image.height == expected.height
                        && speakers.SequenceEqual(expected.lines.Select(line => line.speaker))
                        && lines.SequenceEqual(expected.lines.Select(line => line.text)), fixture.folder + " Canvas image and ordered text match WPF");
                }
            }
            manifest.text = Path.Combine(root, suite.packages[0].folder, "missing", "manifest.json");
            Click(loadButton);
            Check(!preview.HasPackage && !session.HasPackage && !result.GetComponentsInChildren<RawImage>().Any(),
                "Failed replacement clears the previous preview");
            File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
        }
    }
}
