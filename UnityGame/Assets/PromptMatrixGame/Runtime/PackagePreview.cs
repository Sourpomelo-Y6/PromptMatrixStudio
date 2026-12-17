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
        public Package Package { get; private set; }
        public string ManifestPath { get; private set; }
        public string ManifestFingerprint { get; private set; }
        public bool HasPackage => ManifestPath != null;
        public Character[] Employees { get; private set; }
        public Interaction[] Interactions { get; private set; }
        public Character Employee { get; private set; }
        public Interaction Interaction { get; private set; }
        public Label Action { get; private set; }
        public Label Reaction { get; private set; }
        public Scene Cell { get; private set; }
        public int VariantIndex { get; private set; }
        private Variant[] variants;
        public int VariantCount => variants?.Length ?? 0;
        public Variant Variant => variants?[VariantIndex];
        public Character[] Partners { get; private set; }
        public Character Partner { get; private set; }
        private bool playerRole;
        public bool IsPlayer
        {
            get => Package?.Independent == true ? Partner?.partner_role == "player" : playerRole;
            set => playerRole = value;
        }

        public void SelectPartner(Character partner)
        {
            if (partner == Partner || !Partners.Contains(partner)) return;
            Partner = partner;
            VariantIndex = 0;
            variants = PackageSceneText.Resolve(Package, Cell, Partner);
        }
        public Texture2D Image { get; private set; }
        public string ImagePath { get; private set; }
        public string Message { get; private set; }

        public void Open(Package package, string path, string fingerprint = null)
        {
            if (!package.FullInteraction)
                throw new InvalidDataException("収録素材の確認には版3または版4が必要です。");
            Dispose();
            Package = package;
            ManifestPath = path;
            ManifestFingerprint = fingerprint;
            directory = Path.GetDirectoryName(path);
            scenes = package.scenes.ToDictionary(scene => scene.Identity);
            var employeeIds = package.scenes.Select(cell => cell.character_id).ToHashSet();
            Employees = package.characters.Where(employee => employeeIds.Contains(employee.character_id)).ToArray();
            Interactions = package.interaction_types;
            Partners = package.Independent ? package.characters.Where(c => c.character_type == "customer_or_player").ToArray()
                : Array.Empty<Character>();
            Partner = Partners.FirstOrDefault();
            IsPlayer = false;
            var scope = package.scope.mode == PackageReader.AllScope ? "全件出力" : "交流全セル出力";
            status = $"{scope}（版{package.schema_version}）／収録 {scenes.Count} セル";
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
            variants = null;
            var label = $"{Employee.name}／{Interaction.name}／{Action.name} × {Reaction.name}";
            try
            {
                if (!scenes.TryGetValue((employee.character_id, interaction.interaction_type_id, action.id, reaction.id), out var scene))
                    throw new InvalidDataException("選択したセルは未収録です。");
                Cell = scene;
                variants = PackageSceneText.Resolve(Package, scene, Partner);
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
            if (Cell != null && index >= 0 && index < VariantCount) VariantIndex = index;
        }

        public IEnumerable<(string Speaker, string Text)> Lines() => Image != null && Variant != null
            ? PackageSceneText.Read(Variant, Employee.name, IsPlayer)
            : Array.Empty<(string, string)>();

        public void Dispose()
        {
            PackageReader.ReleaseImage(Image);
            Image = null;
            ImagePath = null;
            Cell = null;
            variants = null;
            scenes = null;
            Partners = null;
            Partner = null;
            Employees = null;
            Interactions = null;
            Employee = null;
            Interaction = null;
            Action = null;
            Reaction = null;
            Package = null;
            ManifestPath = null;
            ManifestFingerprint = null;
        }
    }
}
