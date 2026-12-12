using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Models;

namespace PromptMatrixStudio.Services
{
    public static class NormalPlayPackage
    {
        public static NormalPlaySession Start(GamePackage package, string directory, string employeeId, string customerId,
            string interactionId, int stamina = NormalPlayRules.DefaultStamina, uint seed = NormalPlayRules.DefaultSeed)
            => Start(package, directory, employeeId, customerId, interactionId, stamina, seed, null);

        public static NormalPlaySession Start(GamePackage package, string directory, string employeeId, string customerId,
            string interactionId, int stamina, uint seed, Action<BitmapImage> receiveImage)
        {
            if (package.SchemaVersion != 2 || package.RuleVersion != 1)
                throw new InvalidDataException("通常交流にはパッケージ版2・ルール版1が必要です。");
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
                    var variants = Find(action, reaction)?.Variants;
                    if (variants == null || variants.Count == 0) throw new InvalidDataException("採用素材がありません。");
                    var variant = variants[visits % variants.Count];
                    try
                    {
                        var path = GamePackageStorage.ResolveImage(directory, variant.Image);
                        var image = GamePackageStorage.ReadImage(path);
                        variant.Dialogue.TryGetValue("ja", out var dialogue);
                        variant.Narration.TryGetValue("ja", out var narration);
                        var asset = new NormalPlayAsset(variant.Id, path, dialogue, narration);
                        receiveImage?.Invoke(image);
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
