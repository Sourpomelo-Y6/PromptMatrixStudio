using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public static class NormalPlayPackage
    {
        internal static bool Supports(Package package) => package?.schema_version switch
        {
            2 => package.rule_version == 1,
            PackageReader.PreviewVersion => package.rule_version == 0 || package.rule_version == 1,
            PackageReader.IndependentVersion => package.rule_version == 0,
            _ => false
        };

        public static NormalPlaySession Start(Package package, string directory, string employeeId, string customerId,
            string interactionId, int stamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed,
            Action<Texture2D> receiveImage = null, Action<Variant> receiveVariant = null)
        {
            if (!Supports(package))
                throw new InvalidDataException("通常交流にはパッケージ版2～4と、対応するルール版が必要です。");
            var employee = package.characters.SingleOrDefault(c => c.character_id == employeeId && c.character_type == "employee");
            var customer = package.characters.SingleOrDefault(c => c.character_id == customerId && c.character_type == "customer_or_player");
            var interaction = package.interaction_types.SingleOrDefault(i => i.interaction_type_id == interactionId);
            if (employee == null || customer == null || interaction == null)
                throw new InvalidDataException("従業員・客・交流の選択が不正です。");

            Scene Find(string action, string reaction) => package.FindScene(new Cell
            {
                character_id = employeeId, interaction_type_id = interactionId, action_id = action, reaction_id = reaction
            });

            return new NormalPlaySession(employee.feature_ids, customer.preferred_feature_ids,
                interaction.actions.Select(action => action.id), (action, reaction) => Find(action, reaction) != null,
                (action, reaction, visits) =>
                {
                    var scene = Find(action, reaction);
                    var variants = scene == null ? null : PackageSceneText.Resolve(package, scene, customer);
                    if (variants == null || variants.Length == 0) throw new InvalidDataException("採用素材がありません。");
                    var variant = variants[visits % variants.Length];
                    try
                    {
                        var path = PackageReader.ImagePath(directory, variant.image);
                        var asset = new NormalPlayAsset(variant.id, path, variant.dialogue?.ja, variant.narration?.ja,
                            allowMissingNarration: package.Independent);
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
                }, stamina, seed);
        }
    }
}
