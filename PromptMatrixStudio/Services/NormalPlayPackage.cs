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
        internal static bool Supports(GamePackage package) => package?.SchemaVersion switch
        {
            2 => package.RuleVersion == 1,
            GamePackageStorage.FullInteractionVersion => package.RuleVersion is 0 or 1,
            GamePackageStorage.IndependentTextVersion => package.RuleVersion == 0,
            _ => false
        };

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
            if (!Supports(package))
                throw new InvalidDataException("通常交流にはパッケージ版2～4と、対応するルール版が必要です。");
            var employee = package.Characters.SingleOrDefault(c => c.Id == employeeId && c.CharacterType == Character.EmployeeType);
            var customer = package.Characters.SingleOrDefault(c => c.Id == customerId && c.CharacterType == Character.CustomerOrPlayerType);
            var interaction = package.Interactions.SingleOrDefault(i => i.Id == interactionId);
            if (employee == null || customer == null || interaction == null)
                throw new InvalidDataException("従業員・客・交流の選択が不正です。");

            PackageScene Find(string action, string reaction) => package.FindScene(new PackageCell
            {
                CharacterId = employeeId, InteractionId = interactionId, ActionId = action, ReactionId = reaction
            });

            return new NormalPlaySession(employee.FeatureIds, customer.PreferredFeatureIds,
                interaction.Actions.Select(action => action.Id), (action, reaction) => Find(action, reaction) != null,
                (action, reaction, visits) =>
                {
                    var scene = Find(action, reaction);
                    var variants = scene == null ? null : PackageSceneText.Resolve(package, scene, customer);
                    if (variants == null || variants.Count == 0) throw new InvalidDataException("採用素材がありません。");
                    var variant = variants[visits % variants.Count];
                    try
                    {
                        var path = GamePackageStorage.ResolveImage(directory, variant.Image);
                        var image = GamePackageStorage.ReadImage(path);
                        var dialogue = variant.Dialogue?.GetValueOrDefault("ja");
                        var narration = variant.Narration?.GetValueOrDefault("ja");
                        var asset = new NormalPlayAsset(variant.Id, path, dialogue, narration,
                            allowMissingNarration: package.SchemaVersion == GamePackageStorage.IndependentTextVersion);
                        receiveAsset?.Invoke(image, variant);
                        return asset;
                    }
                    catch (Exception ex) when (ex is FormatException || ex is NotSupportedException || ex is ArgumentException
                        || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is System.Security.SecurityException
                        || ex is System.Runtime.InteropServices.COMException)
                    {
                        throw new InvalidDataException(ex.Message, ex);
                    }
                }, stamina, seed);
        }
    }
}
