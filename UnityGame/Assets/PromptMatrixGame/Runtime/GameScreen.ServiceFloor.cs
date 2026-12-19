using System;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private RectTransform floorView;
        private bool viewingStore;
        private static readonly Color Pine = new Color32(7, 56, 46, 255);
        private static readonly Color Brass = new Color32(225, 181, 98, 255);
        private static readonly Color Paper = new Color32(255, 246, 221, 255);
        private static readonly Color Ink = new Color32(65, 42, 25, 255);

        // All bounds are fractions of the parent, measured from its top left.
        private RectTransform Area(Transform parent, string name, float x, float y, float w, float h)
        {
            var r = Rect(name, parent, 0, 0, 0, 0);
            r.anchorMin = new Vector2(x, 1-y-h);
            r.anchorMax = new Vector2(x+w, 1-y);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        private static void Fill(RectTransform r, Color color)
        {
            r.gameObject.AddComponent<Image>().color = color;
        }

        private static void Rim(RectTransform r, Color color, float width = 2)
        {
            var outline = r.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(width, -width);
        }

        private Text Caption(RectTransform r, string value, int size, Color color, bool bold = false)
        {
            var t = Label(r, value, size);
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = size;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private void Sign(RectTransform r, string caption, Color shade, Action click = null, bool refresh = true)
        {
            var plaque = r.gameObject.AddComponent<StorePlaque>();
            plaque.color = shade;
            plaque.raycastTarget = click != null;
            var dark = shade == Pine;
            Caption(Area(r, "Caption", .03f, .04f, .94f, .92f), caption, dark ? 26 : 22,
                dark ? Paper : Pine, true);
            if (click == null) return;
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = plaque;
            button.onClick.AddListener(() =>
            {
                if (!button.isActiveAndEnabled || !button.IsInteractable()) return;
                click();
                if (refresh) Refresh();
            });
        }

        private void RenderFloor()
        {
            bool seating = DeskPhase == ServicePhase.Seating;
            floorView = Area(transformCanvas, "StoreFloor", 0, 0, 1, 1);
            Fill(floorView, Pine);
            var bar = Area(floorView, "Status", 0, 0, 1, .078f);
            Caption(Area(bar, "Store", .01f, .1f, .17f, .8f), "◆　営業中", 25, Brass, true);
            Caption(Area(bar, "Seats", .22f, .1f, .18f, .8f), DeskOccupied ? "空席　0 / 1" : "空席　1 / 1", 22, Paper);
            Caption(Area(bar, "Visits", .46f, .1f, .22f, .8f), $"接客完了　{serviceV2?.CompletedCount ?? service.CompletedCount} 件", 22, Paper);
            Caption(Area(bar, "Sales", .72f, .1f, .26f, .8f), $"累計売上　{(serviceV2?.Sales ?? service.Sales):N0} 円", 24, Paper, true);
            foreach (var x in new[] { .19f, .43f, .7f }) Fill(Area(bar, "Divider", x, .25f, .001f, .5f), Brass);
            Fill(Area(floorView, "Frame", 0, .078f, 1, .813f), Brass);
            bool billing = serviceV2 != null && (DeskPhase == ServicePhase.Checkout || DeskPhase == ServicePhase.Complete);
            float split = billing ? .635f : .72f;
            var map = Area(floorView, "Map", .003f, .083f, split - .007f, .803f);
            map.gameObject.AddComponent<RawImage>().texture = Resources.Load<Texture2D>("Store/Floor");
            var table = Resources.Load<Texture2D>("Store/Table");
            for (int i = 0; i < 4; i++)
            {
                var seat = Area(map, $"Seat{i+1:00}", .068f + .455f*(i%2), .115f + .35f*(i/2), .41f, .34f);
                var picture = seat.gameObject.AddComponent<RawImage>();
                picture.texture = table;
                picture.raycastTarget = false;
                if (i == 0 && DeskOccupied)
                {
                    RenderOccupiedSeat(seat, picture);
                    continue;
                }
                if (i != 0) picture.color = new Color(.73f, .81f, .92f, 1);
                var label = Caption(Area(seat, "State", .17f, .35f, .66f, .30f),
                    i == 0 ? (seating ? "01　案内中" : "01　空席") : $"0{i+1}　未開放", i == 0 ? 32 : 25, Ink, true);
                Rim(label.rectTransform, Paper, 1);
            }
            Sign(Area(map, "Lounge", .16f, .84f, .32f, .086f), "休 憩 所", new Color32(228, 236, 200, 255));
            Sign(Area(map, "Reception", .52f, .84f, .32f, .086f), "受　付", new Color32(255, 225, 191, 255));

            var desk = Area(floorView, "Desk", split, .083f, .997f - split, .803f);
            Fill(desk, Paper);
            Fill(Area(desk, "Border", .025f, .015f, .95f, .97f), Brass);
            Fill(Area(desk, "Inner", .029f, .018f, .942f, .964f), Paper);
            var nav = Area(floorView, "Navigation", 0, .89f, 1, .11f);
            Sign(Area(nav, "Current", .03f, .18f, .14f, .64f), "店　内", new Color32(238, 215, 155, 255));
            if (DeskPhase == ServicePhase.Checkout || DeskPhase == ServicePhase.Complete)
            {
                if (serviceV2 != null) RenderRule2Checkout(desk, nav);
                else RenderCheckoutPanel(desk, nav);
                return;
            }
            if (viewingStore)
            {
                RenderVisitPanel(desk, nav);
                return;
            }
            if (seating)
            {
                RenderSeating(desk, nav);
                return;
            }
            RenderReception(desk, nav);
        }

        private void RenderReception(RectTransform desk, RectTransform nav)
        {
            Caption(Area(desk, "Title", .05f, .055f, .9f, .08f), "◇　来 客 受 付　◇", 28, Pine, true);
            Caption(Area(desk, "Subtitle", .05f, .135f, .9f, .045f), "―   R E C E P T I O N   ―", 15, Ink);
            Area(desk, "Card", .08f, .24f, .84f, .31f).gameObject.AddComponent<StorePlaque>().color =
                new Color32(247, 229, 191, 255);
            Caption(Area(desk, "Number", .1f, .265f, .8f, .06f), "01 番席", 22, Ink);
            Caption(Area(desk, "State", .1f, .335f, .8f, .10f), "来客待ち", 32, Pine, true);
            Caption(Area(desk, "Availability", .1f, .45f, .8f, .06f), "ご案内できます", 18, Ink);
            bool guests = session.Guests.Length > 0;
            Caption(Area(desk, "Info", .07f, .605f, .86f, .135f),
                guests ? "お客様を迎えて、担当と\n交流の種類を選びましょう。" : "パッケージに客が登録されていません。", 19, Ink);
            var revision = serviceV2?.Revision;
            if (guests) Sign(Area(desk, "Receive", .08f, .80f, .84f, .12f), "次の客を迎える", Pine, () => { if (revision.HasValue) serviceV2.ReceiveCustomer(revision.Value); else service.ReceiveCustomer(); });

            Caption(Area(nav, "Save", .19f, .1f, .56f, .8f), session.Independent ?
                "配席から精算まで自動保存" : "精算・取消時に自動保存", 18, Paper);
            Sign(Area(nav, "Back", .77f, .18f, .20f, .64f), "単独交流へ戻る", Pine, LeaveService);
        }
    }
}
