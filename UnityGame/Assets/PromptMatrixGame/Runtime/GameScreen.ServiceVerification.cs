using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void VerifyServiceButtons(string reportPath)
        {
            var checks = new List<string>();
            void ReadResult()
            {
                if (hasNextPage) Click("次へ");
                Click(ReadCaption);
            }
            Button Click(string caption)
            {
                var button = transformCanvas.GetComponentsInChildren<Button>().Single(item => item.GetComponentInChildren<Text>().text == caption);
                if (!button.IsInteractable()) throw new InvalidOperationException("UI button disabled: " + caption);
                button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                return button;
            }
            void Check(bool valid, string label)
            {
                if (!valid) throw new InvalidOperationException(label + ": " + session.Message);
                checks.Add(label);
            }
            void Play(string caption) { Click(caption); ReadResult(); }
            void MatchThree() { for (var i = 0; i < 3; i++) Play("相手に合わせる（消費体力 1）"); }
            void ReceiveAndSeat() { Click("次の客を迎える"); Click("配席して開始"); }

            Click("参加者を選び直す");
            Click("1席営業へ");
            Check(service.Phase == ServicePhase.Waiting && !service.SeatOccupied && service.Sales == 0, "Open an empty seat");
            ReceiveAndSeat();
            Check(service.SeatOccupied && session.MatchingFeatures == "なし" && !loadButton.IsInteractable(), "First customer seated and package locked");
            MatchThree();
            var first = service.Pending;
            Check(first.Satisfaction == 40 && first.Fee == 500 && service.Sales == 0, "First checkout shows 40 and 500 before settlement");
            var firstButton = Click("精算する");
            firstButton.onClick.Invoke();
            Check(!service.SeatOccupied && service.Sales == 500 && service.CompletedCount == 1, "Duplicate checkout keeps one 500-yen receipt");
            ReceiveAndSeat();
            Check(session.MatchingFeatures == "丁寧" && session.TurnCount == 0 && session.RemainingStamina == 5, "Next customer starts a fresh exchange");
            MatchThree();
            var second = service.Pending;
            firstButton.onClick.Invoke();
            Check(second.Id != first.Id && service.Phase == ServicePhase.Checkout && service.SeatOccupied
                && service.Pending == second && service.Sales == 500, "Old checkout request cannot settle the next customer");
            Check(second.Satisfaction == 70 && second.Fee == 600, "Second checkout shows 70 and 600");
            Click("精算する");
            Check(!service.SeatOccupied && service.Sales == 1100 && service.CompletedCount == 2, "Two receipts total 1100 and free the seat");
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(choices);
            LayoutRebuilder.ForceRebuildLayoutImmediate(result);
            Capture(Path.Combine(Path.GetDirectoryName(reportPath), "unity-service-checkout.png"));

            ReceiveAndSeat();
            Click("交流を終える");
            Check(service.Pending.Cancelled && service.Pending.Fee == 0 && !service.Pending.Satisfaction.HasValue, "Zero turns cancel with zero fee");
            Click("取消を確定");
            Check(!service.SeatOccupied && service.Sales == 1100 && service.CompletedCount == 2, "Cancellation preserves the totals");
            ReceiveAndSeat();
            Play("相手に合わせる（消費体力 1）");
            Click("交流を終える");
            Check(service.Pending.End == NormalPlayEnd.Manual && service.Pending.Satisfaction == 55 && service.Pending.Fee == 500, "One-action manual end charges 500");
            Click("精算する");

            ReceiveAndSeat();
            Play("激しく動かす（消費体力 2）");
            var path = session.ResultImagePath;
            var bytes = File.ReadAllBytes(path);
            try
            {
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
                Click("激しく動かす（消費体力 2）");
                Check(session.TurnCount == 1 && service.Phase == ServicePhase.Serving, "Failed action remains outside checkout history");
            }
            finally { File.WriteAllBytes(path, bytes); }
            Play("激しく動かす（消費体力 2）");
            Play("相手に合わせる（消費体力 1）");
            Check(service.Pending.NormalCount == 1 && service.Pending.ConfusedCount == 2 && service.Pending.End == NormalPlayEnd.Stamina
                && service.Pending.Satisfaction == 30 && service.Pending.Fee == 400, "Stamina end takes priority and uses only committed actions");
            Click("精算する");
            Click("次の客を迎える");
            Click("見送る");
            Check(!service.SeatOccupied && service.Phase == ServicePhase.Waiting && service.Sales == 2000 && service.CompletedCount == 4,
                "Turning away leaves totals unchanged");
            Check(ServiceReceipt.FeeFor(39) == 400 && ServiceReceipt.FeeFor(40) == 500
                && ServiceReceipt.FeeFor(59) == 500 && ServiceReceipt.FeeFor(60) == 600, "Fee boundaries match the design");

            File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
            Click("単独交流へ戻る");
            Click("開始");
            Click("激しく動かす（消費体力 2）");
        }
    }
}
