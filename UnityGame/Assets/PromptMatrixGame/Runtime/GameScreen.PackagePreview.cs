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

        private void EnterNormalFromPreview()
        {
            session.Open(preview.Package, preview.ManifestPath, preview.ManifestFingerprint);
            session.Select(preview.Employee, preview.Partner ?? session.Customer, preview.Interaction);
            choices.anchoredPosition = result.anchoredPosition = Vector2.zero;
        }

        private void ReturnToPreview()
        {
            session.ClearPackage();
            choices.anchoredPosition = result.anchoredPosition = Vector2.zero;
        }

        private void RenderPreview()
        {
            RowButton(choices, "通常交流へ", EnterNormalFromPreview, true, name: "EnterNormalFromPreview");
            RowText(choices, "従業員", 23);
            foreach (var employee in preview.Employees)
                RowButton(choices, employee.name,
                    () => preview.SelectCell(employee, preview.Interaction, preview.Action, preview.Reaction), true,
                    employee == preview.Employee, "Employee:" + employee.character_id);

            if (preview.Package.Independent)
            {
                RowText(choices, "客、またはプレイヤー", 23);
                foreach (var partner in preview.Partners)
                    RowButton(choices, partner.name, () => preview.SelectPartner(partner), true,
                        partner == preview.Partner, "Partner:" + partner.character_id);
            }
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
            if (!preview.Package.Independent)
            {
                Button(Rect("Role:customer", options, 0, 0, 108, 40), "客", () => preview.IsPlayer = false, true, !preview.IsPlayer);
                Button(Rect("Role:player", options, 116, 0, 108, 40), "プレイヤー", () => preview.IsPlayer = true, true, preview.IsPlayer);
            }
            var variants = preview.VariantCount;
            for (var index = 0; index < variants; index++)
            {
                var choice = index;
                Button(Rect("Variant:" + choice, options, (preview.Package.Independent ? 0 : 256) + choice * 102, 0, 94, 40), $"{choice + 1}案目",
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

        private void VerifyExchangePages(PreviewText[] expected)
        {
            var lines = new System.Collections.Generic.List<string>();
            var speakers = new System.Collections.Generic.List<string>();
            for (int page = 0; page < 2; page++)
            {
                var message = exchangeView.Find("Message");
                var name = message.Find("Speaker/Name");
                if (name != null) speakers.Add(name.GetComponent<Text>().text);
                lines.AddRange(message.Find("Viewport/Lines").GetComponentsInChildren<Text>().Select(t => t.text));
                if (!hasNextPage) break;
                exchangeView.Find("Controls/Next").GetComponent<Button>().onClick.Invoke();
            }
            var names = expected.Where(line => line.speaker != "発言前の描写" && line.speaker != "発言後の描写")
                .Select(line => line.speaker == "客" ? session.Customer.name : line.speaker);
            if (!lines.SequenceEqual(expected.Select(line => line.text)) || !speakers.SequenceEqual(names)
                || exchangeView.Find("Scene/Artwork").GetComponent<RawImage>().texture != session.Image)
                throw new InvalidOperationException("Exchange pages differ from WPF");
        }

        private void VerifyIndependentButtons(string root)
        {
            var suite = JsonUtility.FromJson<IndependentSuite>(File.ReadAllText(PackageReader.Resolve(Path.Combine(root, "wpf.json"))));
            Button[] Buttons() => transformCanvas.GetComponentsInChildren<Button>();
            Button Named(string name) => Buttons().Single(b => b.name == name);
            void Click(Button button)
            {
                if (!button.interactable) throw new InvalidOperationException("Button unavailable: " + button.name);
                button.onClick.Invoke();
            }
            void CheckLines(string prefix, PreviewText[] expected)
            {
                var labels = result.GetComponentsInChildren<Text>();
                if (!labels.Where(t => t.name == prefix + "Speaker").Select(t => t.text).SequenceEqual(expected.Select(t => t.speaker))
                    || !labels.Where(t => t.name == prefix + "Line").Select(t => t.text).SequenceEqual(expected.Select(t => t.text)))
                    throw new InvalidOperationException(prefix + " version 4 text differs from WPF");
            }

            Verification.VerifyRule2Packages(root);
            manifest.text = Path.Combine(root, "v2-single", "manifest.json");
            Click(loadButton);
            Click(Named("EnterNormalFromPreview"));
            if (!session.IsRuleV2 || session.AvailableActions.Length != 4 ||
                Buttons().Any(b => b.interactable && (b.GetComponentInChildren<Text>().text == "開始"
                    || b.GetComponentInChildren<Text>().text == "1席営業へ")))
                throw new InvalidOperationException("Rule 2 selection controls");

            manifest.text = Path.Combine(root, "all", "manifest.json");
            Click(loadButton);
            var row = suite.rows.First(r => r.is_player && r.variant_index == 2 && r.lines.Length == 4);
            Click(Named("Employee:" + row.character_id));
            Click(Named("Interaction:" + row.interaction_type_id));
            Click(Named("Action:" + row.action_id));
            Click(Named("Reaction:" + row.reaction_id));
            Click(Named("Partner:" + row.partner_id));
            Click(Named("Variant:2"));
            CheckLines("Preview", row.lines);

            manifest.text = Path.Combine(root, "single", "manifest.json");
            Click(loadButton);
            Click(Named("Partner:" + row.partner_id));
            Click(Named("EnterNormalFromPreview"));
            if (!session.IsPlayer || Named("DemoRole:customer").interactable || Named("DemoRole:player").interactable
                || !Buttons().Any(b => b.GetComponentInChildren<Text>().text == "1席営業へ"))
                throw new InvalidOperationException("Version 4 participant or service controls");
            Click(Buttons().Single(b => b.GetComponentInChildren<Text>().text == "開始"));
            foreach (var turn in suite.turns)
            {
                Click(Named("DemoAction:" + turn.action_id));
                VerifyExchangePages(turn.lines);
                if (!Verification.MatchesNormalV3Turn(session, turn)) throw new InvalidOperationException("Version 4 Canvas turn");
                Click(Buttons().Single(b => b.GetComponentInChildren<Text>().text == "読み終えた"));
            }
            Debug.Log("PROMPT_MATRIX_INDEPENDENT_UI_OK");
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

        private void VerifyNormalV3Buttons(string root, string reportPath)
        {
            var checks = new List<string>();
            void Check(bool valid, string description)
            {
                if (!valid) throw new InvalidOperationException(description + "／" + session.Message);
                checks.Add(description);
            }
            Button[] Buttons() => transformCanvas.GetComponentsInChildren<Button>();
            Button ByName(string name) => Buttons().Single(button => button.name == name);
            Button ByCaption(string caption) => Buttons().Single(button => button.GetComponentInChildren<Text>().text == caption);
            void Click(Button button)
            {
                if (!button.interactable) throw new InvalidOperationException("Button unavailable: " + button.name);
                button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            }

            var suite = Verification.ReadNormalV3Suite(root);
            foreach (var fixture in suite.cases.Where(item => item.use_canvas))
            {
                var first = fixture.turns[0];
                manifest.text = Path.Combine(root, fixture.folder, "manifest.json");
                Click(loadButton);
                Click(ByName("Employee:" + first.character_id));
                Click(ByName("Interaction:" + first.interaction_type_id));
                Click(ByName("Role:player"));
                Click(ByName("EnterNormalFromPreview"));
                Check(session.IsFullInteraction && session.Employee.character_id == first.character_id
                    && session.Interaction.interaction_type_id == first.interaction_type_id && !session.IsPlayer
                    && !Buttons().Any(button => button.GetComponentInChildren<Text>().text == "1席営業へ"),
                    fixture.folder + " opens normal selection from preview without offering service");
                Click(ByName("DemoCustomer:" + fixture.customer_id));
                Click(ByName(fixture.is_player ? "DemoRole:player" : "DemoRole:customer"));
                Click(ByCaption("開始"));
                Check(!Buttons().Any(b => b.name.StartsWith("DemoRole:")),
                    fixture.folder + " locks the role during play");
                foreach (var expected in fixture.turns)
                {
                    if (fixture.folder == "moved-library" && expected.number == 2)
                    {
                        var imagePath = session.ResultImagePath;
                        File.Move(imagePath, imagePath + ".off");
                        try
                        {
                            Click(ByName("DemoAction:" + expected.action_id));
                            Check(session.State == PlayState.Playing && session.TurnCount == 1
                                && session.RemainingStamina == first.stamina && session.NormalPlaySeed == first.seed,
                                "Canvas leaves a failed turn ready to retry");
                        }
                        finally { File.Move(imagePath + ".off", imagePath); }
                    }
                    Click(ByName("DemoAction:" + expected.action_id));
                    VerifyExchangePages(expected.lines);
                    Check(Verification.MatchesNormalV3Turn(session, expected),
                        fixture.folder + " Canvas result matches WPF turn " + expected.number);
                    Click(ByCaption("読み終えた"));
                }
                Click(ByCaption("参加者を選び直す"));
                Click(ByName("ReturnToPreview"));
                Check(!session.HasPackage && preview.HasPackage && preview.Employee.character_id == first.character_id
                    && preview.Interaction.interaction_type_id == first.interaction_type_id && title.text.Contains("収録素材の確認"),
                    fixture.folder + " returns to the previous asset selection");
            }
            File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
        }
    }
}
