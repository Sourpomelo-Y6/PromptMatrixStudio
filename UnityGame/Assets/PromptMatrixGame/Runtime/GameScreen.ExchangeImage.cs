using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void RenderSceneArt(RectTransform scene)
        {
            scene.gameObject.AddComponent<RectMask2D>();
            var backdrop = Area(scene, "Cafe", 0, 0, 1, 1);
            var cafe = backdrop.gameObject.AddComponent<RawImage>();
            cafe.texture = Resources.Load<Texture2D>("Store/Cafe");
            if (cafe.texture != null)
            {
                backdrop.pivot = new Vector2(.5f, .5f);
                var crop = backdrop.gameObject.AddComponent<AspectRatioFitter>();
                crop.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                crop.aspectRatio = (float)cafe.texture.width / cafe.texture.height;
            }
            if (session.Image == null)
            {
                Sign(Area(scene, "Welcome", .26f, .39f, .48f, .22f), session.IsTransition ? session.ActionName : session.Employee.name + " と交流を開始", Pine);
                return;
            }
            cafe.color = new Color(.68f, .71f, .71f);
            var image = FitArtwork(scene, session.Image);
            Rim(image, Brass, 2);
            var tag = Area(scene, "ZoomHint", .867f, .03f, .115f, .09f);
            Fill(tag, Pine);
            Rim(tag, Brass);
            Caption(Area(tag, "Label", 0, 0, 1, 1), "＋ 拡大", 18, Paper, true);
            var button = scene.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (!button.isActiveAndEnabled || zoomView != null) return;
                zoomView = Area(transformCanvas, "Zoom", 0, 0, 1, 1);
                Fill(zoomView, new Color(.015f, .04f, .035f, .98f));
                FitArtwork(Area(zoomView, "Frame", .01f, .01f, .98f, .98f), session.Image);
                var close = Area(zoomView, "Close", .85f, .02f, .14f, .064f);
                Fill(close, Pine);
                Rim(close, Brass);
                Caption(Area(close, "Label", 0, 0, 1, 1), "× 閉じる  Esc", 18, Paper, true);
                var dismiss = zoomView.gameObject.AddComponent<Button>();
                dismiss.transition = Selectable.Transition.None;
                dismiss.onClick.AddListener(CloseZoom);
                exchangeView.gameObject.SetActive(false);
                EventSystem.current.SetSelectedGameObject(dismiss.gameObject);
            });
        }

        // The caller retains ownership of the texture.
        private RectTransform FitArtwork(RectTransform parent, Texture2D image)
        {
            var r = Area(parent, "Artwork", 0, 0, 1, 1);
            r.pivot = new Vector2(.5f, .5f);
            r.gameObject.AddComponent<RawImage>().texture = image;
            var fit = r.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)image.width / image.height;
            return r;
        }

        private void Update()
        {
            if (multiRoot != null) { UpdateMulti(); return; }
            if (finishDialog != null && Input.GetKeyDown(KeyCode.Escape)) Refresh();
            else if (historyView != null && Input.GetKeyDown(KeyCode.Escape)) CloseHistory();
            else if (zoomView != null && Input.GetKeyDown(KeyCode.Escape)) CloseZoom();
        }

        private void CloseZoom()
        {
            if (zoomView == null) return;
            zoomView.gameObject.SetActive(false);
            Destroy(zoomView.gameObject);
            zoomView = null;
            exchangeView.gameObject.SetActive(true);
        }
    }
}