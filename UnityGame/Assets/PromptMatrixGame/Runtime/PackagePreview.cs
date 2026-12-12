using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PromptMatrixGame
{
    internal sealed class PackagePreview : IDisposable
    {
        private Dictionary<(string, string, string, string), Scene> scenes;
        private string directory, status;
        public string ManifestPath { get; private set; }
        public bool HasPackage => ManifestPath != null;
        public Character[] Employees { get; private set; }
        public Interaction[] Interactions { get; private set; }
        public Character Employee { get; private set; }
        public Interaction Interaction { get; private set; }
        public Label Action { get; private set; }
        public Label Reaction { get; private set; }
        public Scene Cell { get; private set; }
        public int VariantIndex { get; private set; }
        public Variant Variant => Cell?.variants[VariantIndex];
        public bool IsPlayer { get; set; }
        public Texture2D Image { get; private set; }
        public string ImagePath { get; private set; }
        public string Message { get; private set; }

        public void Open(Package package, string path)
        {
            if (package.schema_version != PackageReader.PreviewVersion)
                throw new InvalidDataException("収録素材の確認には版3が必要です。");
            Dispose();
            ManifestPath = path;
            directory = Path.GetDirectoryName(path);
            scenes = package.scenes.ToDictionary(scene => scene.Identity);
            var employeeIds = package.scenes.Select(cell => cell.character_id).ToHashSet();
            Employees = package.characters.Where(employee => employeeIds.Contains(employee.character_id)).ToArray();
            Interactions = package.interaction_types;
            IsPlayer = false;
            var scope = package.scope.mode == PackageReader.AllScope ? "全件出力" : "交流全セル出力";
            status = $"{scope}（版3）／収録 {scenes.Count} セル";
            SelectCell(Employees[0], Interactions[0], Interactions[0].actions[0], Interactions[0].reactions[0]);
        }

        public void SelectCell(Character employee, Interaction interaction, Label action, Label reaction)
        {
            if (Image != null && Employee == employee && Interaction == interaction && Action == action && Reaction == reaction) return;
            Employee = employee;
            Interaction = interaction;
            Action = action;
            Reaction = reaction;
            VariantIndex = 0;
            PackageReader.ReleaseImage(Image);
            Image = null;
            ImagePath = null;
            Cell = null;
            var label = $"{Employee.name}／{Interaction.name}／{Action.name} × {Reaction.name}";
            try
            {
                if (!scenes.TryGetValue((employee.character_id, interaction.interaction_type_id, action.id, reaction.id), out var scene))
                    throw new InvalidDataException("選択したセルは未収録です。");
                Cell = scene;
                var path = PackageReader.ImagePath(directory, Variant.image);
                Image = PackageReader.ReadImage(path);
                ImagePath = path;
                Message = status;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                Message = label + "の素材を表示できません。" + ex.Message;
            }
        }

        public void SelectVariant(int index)
        {
            if (Cell != null && index >= 0 && index < Cell.variants.Length) VariantIndex = index;
        }

        public IEnumerable<(string Speaker, string Text)> Lines()
        {
            if (Image == null || Variant == null) yield break;
            var opening = IsPlayer ? Variant.player_dialogue?.ja : Variant.customer_dialogue?.ja;
            if (!string.IsNullOrWhiteSpace(opening)) yield return (IsPlayer ? "プレイヤー" : "客", opening);
            var before = Variant.pre_dialogue_narration?.ja;
            if (!string.IsNullOrWhiteSpace(before)) yield return ("地の文", before);
            yield return (Employee.name, Variant.dialogue.ja);
            yield return ("描写文", Variant.narration.ja);
        }

        public void Dispose()
        {
            PackageReader.ReleaseImage(Image);
            Image = null;
            ImagePath = null;
            Cell = null;
            scenes = null;
            Employees = null;
            Interactions = null;
            Employee = null;
            Interaction = null;
            Action = null;
            Reaction = null;
            ManifestPath = null;
        }
    }
}
