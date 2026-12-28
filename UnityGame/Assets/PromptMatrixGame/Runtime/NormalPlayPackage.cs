using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public static class NormalPlayPackage
    {
        public static int RuleVersion(Package package) => package == null ? 0 :
            NormalPlayContract.ResolveWithSwitching(package.schema_version, package.rule_version);

        internal static bool Supports(Package package) => RuleVersion(package) != 0;

        public static NormalPlaySession Start(Package package, string directory, string employeeId, string customerId,
            string interactionId, int stamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed,
            Action<Texture2D> receiveImage = null, Action<Variant> receiveVariant = null)
        {
            if (RuleVersion(package) != 1)
                throw new InvalidDataException("この開始処理には通常交流ルール版1が必要です。");
            var source = new SessionSource(package, directory, employeeId, customerId, interactionId, receiveImage, receiveVariant);
            return new NormalPlaySession(source.Employee.feature_ids, source.Customer.preferred_feature_ids,
                source.Actions, source.HasCell, source.Load, stamina, seed);
        }

        internal static NormalPlaySessionV2 StartV2(Package package, string directory, string employeeId, string customerId,
            string interactionId, uint seed, Action<Texture2D> receiveImage, Action<Variant> receiveVariant,
            bool enableSpecials = true, bool ledgerOnly = false)
        {
            if (RuleVersion(package) != 2) throw new InvalidDataException("版4のルール版2が必要です。");
            var source = new SessionSource(package, directory, employeeId, customerId, interactionId, receiveImage, receiveVariant);
            return new NormalPlaySessionV2(source.Employee.feature_ids, source.Customer.preferred_feature_ids,
                source.Actions, source.HasCell, (a, r, n) => source.Load(a, r, n, ledgerOnly), seed, enableSpecials);
        }

        internal static NormalPlaySessionV3 StartV3(Package package, string directory, string employeeId,
            string customerId, string initial, uint seed, Action<Texture2D> image, Action<Variant> variant, bool ledger)
        {
            var sources = package.interaction_types.ToDictionary(i => i.interaction_type_id,
                i => new SessionSource(package, directory, employeeId, customerId, i.interaction_type_id, image, variant));
            var first = sources[initial];
            return new NormalPlaySessionV3(sources.Keys, initial,
                first.Employee.feature_ids.Intersect(first.Customer.preferred_feature_ids).Any(), seed,
                (id, a, r) => sources[id].HasCell(a, r),
                (id, a, r, n) => sources[id].Load(a, r, n, ledger))
                .SetPersonality(package.schema_version == PersonalityContract.Schema
                    ? new ServicePersonality(first.Employee.reaction_style_id, first.Employee.skill_id) : default);
        }

        private sealed class SessionSource
        {
            private readonly Package package;
            private readonly string directory;
            private readonly Interaction interaction;
            private readonly Action<Texture2D> receiveImage;
            private readonly Action<Variant> receiveVariant;
            public Character Employee { get; }
            public Character Customer { get; }
            public System.Collections.Generic.IEnumerable<string> Actions => interaction.actions.Select(a => a.id);

            public SessionSource(Package package, string directory, string employeeId, string customerId, string interactionId,
                Action<Texture2D> receiveImage, Action<Variant> receiveVariant)
            {
                this.package = package;
                this.directory = directory;
                this.receiveImage = receiveImage;
                this.receiveVariant = receiveVariant;
                Employee = package.characters.SingleOrDefault(c => c.character_id == employeeId && c.character_type == "employee");
                Customer = package.characters.SingleOrDefault(c => c.character_id == customerId && c.character_type == "customer_or_player");
                interaction = package.interaction_types.SingleOrDefault(i => i.interaction_type_id == interactionId);
                if (Employee == null || Customer == null || interaction == null)
                    throw new InvalidDataException("従業員・客・交流の選択が不正です。");
            }

            private Scene Find(string action, string reaction) => package.FindScene(new Cell
            {
                character_id = Employee.character_id, interaction_type_id = interaction.interaction_type_id,
                action_id = action, reaction_id = reaction
            });

            public bool HasCell(string action, string reaction) => Find(action, reaction) != null;

            public NormalPlayAsset Load(string action, string reaction, int visits) => Load(action, reaction, visits, false);

            public NormalPlayAsset Load(string action, string reaction, int visits, bool ledgerOnly)
            {
                var scene = Find(action, reaction);
                var variants = scene == null ? null : PackageSceneText.Resolve(package, scene, Customer);
                if (variants == null || variants.Length == 0) throw new InvalidDataException("採用素材がありません。");
                var variant = variants[visits % variants.Length];
                try
                {
                    var path = PackageReader.ImagePath(directory, variant.image);
                    var asset = new NormalPlayAsset(variant.id, path, variant.dialogue?.ja, variant.narration?.ja,
                        allowMissingNarration: package.Independent,
                        variant.customer_dialogue?.ja ?? variant.player_dialogue?.ja, variant.pre_dialogue_narration?.ja);
                    if (ledgerOnly)
                    {
                        receiveVariant?.Invoke(variant);
                        return asset;
                    }
                    var image = PackageReader.ReadImage(path);
                    if (receiveImage == null) PackageReader.ReleaseImage(image);
                    else receiveImage(image);
                    receiveVariant?.Invoke(variant);
                    return asset;
                }
                catch (Exception ex) when (PackageReader.IsDataError(ex))
                {
                    throw new InvalidDataException(ex.Message, ex);
                }
            }
        }
    }
}
