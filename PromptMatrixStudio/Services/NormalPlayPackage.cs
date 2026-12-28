using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Models;

namespace PromptMatrixStudio.Services
{
    public static class NormalPlayPackage
    {
        public static int RuleVersion(GamePackage package) => package == null ? 0 :
            NormalPlayContract.ResolveWithSwitching(package.SchemaVersion, package.RuleVersion);

        internal static bool Supports(GamePackage package) => RuleVersion(package) != 0;

        public static NormalPlaySession Start(GamePackage package, string directory, string employeeId, string customerId,
            string interactionId, int stamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed)
            => Start(package, directory, employeeId, customerId, interactionId, stamina, seed, null);

        public static NormalPlaySession Start(GamePackage package, string directory, string employeeId, string customerId,
            string interactionId, int stamina, uint seed, Action<BitmapImage> receiveImage)
            => StartWithAsset(package, directory, employeeId, customerId, interactionId, stamina, seed,
                (image, _) => receiveImage?.Invoke(image));

        internal static NormalPlaySession StartWithAsset(GamePackage package, string directory, string employeeId, string customerId,
            string interactionId, int stamina, uint seed, Action<BitmapImage, PackageVariant> receiveAsset)
        {
            if (RuleVersion(package) != 1)
                throw new InvalidDataException("この開始処理には通常交流ルール版1が必要です。");
            var source = new SessionSource(package, directory, employeeId, customerId, interactionId, receiveAsset);
            return new NormalPlaySession(source.Employee.FeatureIds, source.Customer.PreferredFeatureIds,
                source.Actions, source.HasCell, source.Load, stamina, seed);
        }

        internal static NormalPlaySessionV2 StartV2(GamePackage package, string directory, string employeeId,
            string customerId, string interactionId, uint seed, Action<BitmapImage, PackageVariant> receiveAsset,
            bool enableSpecials = true)
        {
            if (RuleVersion(package) != 2)
                throw new InvalidDataException("版4パッケージのルール版2を指定してください。");
            var source = new SessionSource(package, directory, employeeId, customerId, interactionId, receiveAsset);
            return new NormalPlaySessionV2(source.Employee.FeatureIds, source.Customer.PreferredFeatureIds,
                source.Actions, source.HasCell, source.Load, seed, enableSpecials);
        }

        internal static NormalPlaySessionV3 StartV3(GamePackage package, string directory, string employeeId,
            string customerId, string initial, uint seed, Action<BitmapImage, PackageVariant> receiveAsset)
        {
            if (RuleVersion(package) != 3) throw new InvalidDataException("ルール版3を指定してください。");
            var sources = package.Interactions.ToDictionary(i => i.Id,
                i => new SessionSource(package, directory, employeeId, customerId, i.Id, receiveAsset));
            var source = sources[initial];
            return new NormalPlaySessionV3(sources.Keys, initial,
                source.Employee.FeatureIds.Intersect(source.Customer.PreferredFeatureIds).Any(), seed,
                (id, a, r) => sources[id].HasCell(a, r), (id, a, r, n) => sources[id].Load(a, r, n))
                .SetPersonality(package.SchemaVersion == PersonalityContract.Schema
                    ? new ServicePersonality(source.Employee.ReactionStyleId, source.Employee.SkillId) : default);
        }

        private sealed class SessionSource
        {
            private readonly GamePackage package;
            private readonly string directory;
            private readonly PackageInteraction interaction;
            private readonly Action<BitmapImage, PackageVariant> receiveAsset;
            public PackageCharacter Employee { get; }
            public PackageCharacter Customer { get; }
            public IEnumerable<string> Actions => interaction.Actions.Select(a => a.Id);

            public SessionSource(GamePackage package, string directory, string employeeId, string customerId,
                string interactionId, Action<BitmapImage, PackageVariant> receiveAsset)
            {
                this.package = package;
                this.directory = directory;
                this.receiveAsset = receiveAsset;
                Employee = package.Characters.SingleOrDefault(c => c.Id == employeeId && c.CharacterType == Character.EmployeeType);
                Customer = package.Characters.SingleOrDefault(c => c.Id == customerId && c.CharacterType == Character.CustomerOrPlayerType);
                interaction = package.Interactions.SingleOrDefault(i => i.Id == interactionId);
                if (Employee == null || Customer == null || interaction == null)
                    throw new InvalidDataException("従業員・客・交流の選択が不正です。");
            }

            private PackageScene Find(string action, string reaction) => package.FindScene(new PackageCell
            {
                CharacterId = Employee.Id, InteractionId = interaction.Id, ActionId = action, ReactionId = reaction
            });

            public bool HasCell(string action, string reaction) => Find(action, reaction) != null;

            public NormalPlayAsset Load(string action, string reaction, int visits)
            {
                var scene = Find(action, reaction);
                var variants = scene == null ? null : PackageSceneText.Resolve(package, scene, Customer);
                if (variants == null || variants.Count == 0) throw new InvalidDataException("採用素材がありません。");
                var variant = variants[visits % variants.Count];
                try
                {
                    var path = GamePackageStorage.ResolveImage(directory, variant.Image);
                    var image = GamePackageStorage.ReadImage(path);
                    var dialogue = variant.Dialogue?.GetValueOrDefault("ja");
                    var narration = variant.Narration?.GetValueOrDefault("ja");
                    var asset = new NormalPlayAsset(variant.Id, path, dialogue, narration,
                        allowMissingNarration: GamePackageStorage.IsIndependent(package.SchemaVersion),
                        variant.CustomerDialogue?.GetValueOrDefault("ja") ?? variant.PlayerDialogue?.GetValueOrDefault("ja"),
                        variant.PreDialogueNarration?.GetValueOrDefault("ja"));
                    receiveAsset?.Invoke(image, variant);
                    return asset;
                }
                catch (Exception ex) when (ex is FormatException || ex is NotSupportedException || ex is ArgumentException
                    || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is System.Security.SecurityException
                    || ex is System.Runtime.InteropServices.COMException)
                {
                    throw new InvalidDataException(ex.Message, ex);
                }
            }
        }
    }
}
