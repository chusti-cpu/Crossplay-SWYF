using static Crossplay.Language;
using UnityEngine;
using UnityEngine.UIElements;
using static Crossplay.Ui;

namespace Crossplay
{
    // Selection coordinates belong to the virtual monitor. No input is sent to the real application.
    internal sealed class VideoCrop
    {
        private readonly VisualElement stage, frame;
        private readonly Image image;
        private readonly Label hint;
        private readonly Button fit, crop;
        private int pointer = -1;
        private Vector2 origin;
        private bool selecting, cropped;
        internal bool Selecting => selecting;

        internal VideoCrop(VisualElement stage, Image image, VisualElement controls)
        {
            this.stage = stage;
            this.image = image;
            frame = new VisualElement { pickingMode = PickingMode.Ignore };
            var s = frame.style;
            s.position = Position.Absolute;
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 2;
            s.borderLeftColor = s.borderRightColor = s.borderTopColor = s.borderBottomColor = Mint;
            s.backgroundColor = new Color(0.35f, 0.9f, 0.79f, 0.12f);
            s.display = DisplayStyle.None;
            stage.Add(frame);

            hint = Text(T("Arrastra para enmarcar el vídeo", "Drag to frame the video"), 15, Ink, true);
            Pad(hint, 14, 6);
            Round(hint, 5);
            hint.style.position = Position.Absolute;
            hint.style.top = 10;
            hint.style.backgroundColor = Mint;
            hint.style.display = DisplayStyle.None;
            stage.Add(hint);

            fit = ActionButton(T("Rellenar", "Fill"), ToggleFit);
            crop = ActionButton(T("Recortar", "Crop"), ToggleSelection);
            controls.Add(fit);
            controls.Add(crop);
            stage.RegisterCallback<PointerDownEvent>(Begin);
            stage.RegisterCallback<PointerMoveEvent>(Move);
            stage.RegisterCallback<PointerUpEvent>(End);
            stage.RegisterCallback<PointerCaptureOutEvent>(_ => CancelDrag());
            stage.RegisterCallback<GeometryChangedEvent>(_ => CancelDrag());
        }

        private void ToggleFit()
        {
            bool fill = image.scaleMode == ScaleMode.ScaleToFit;
            image.scaleMode = fill ? ScaleMode.ScaleAndCrop : ScaleMode.ScaleToFit;
            fit.text = fill ? T("Ajustar", "Fit") : T("Rellenar", "Fill");
        }

        private void ToggleSelection()
        {
            if (cropped)
            {
                image.uv = new Rect(0, 0, 1, 1);
                image.MarkDirtyRepaint();
                cropped = false;
                SetSelecting(false);
            }
            else if (image.image != null && image.style.display != DisplayStyle.None)
            {
                if (image.scaleMode != ScaleMode.ScaleToFit) ToggleFit();
                SetSelecting(!selecting);
            }
        }

        private void SetSelecting(bool active)
        {
            selecting = active;
            CancelDrag();
            hint.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            fit.style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
            crop.text = active ? T("Cancelar", "Cancel") : cropped ? T("Quitar recorte", "Reset crop") : T("Recortar", "Crop");
        }

        internal void Pause()
        {
            if (selecting) SetSelecting(false);
        }

        private void CancelDrag()
        {
            int id = pointer;
            pointer = -1;
            frame.style.display = DisplayStyle.None;
            if (id >= 0 && stage.HasPointerCapture(id)) stage.ReleasePointer(id);
        }

        // Fit mode centers the whole texture inside the stage, with bars on at most one axis.
        private Rect Picture()
        {
            var t = image.image;
            var bounds = stage.contentRect;
            float scale = Mathf.Min(bounds.width / t.width, bounds.height / t.height);
            var size = new Vector2(t.width, t.height) * scale;
            return new Rect(bounds.center - size / 2f, size);
        }

        private static Vector2 Limit(Vector2 point, Rect area) =>
            new Vector2(Mathf.Clamp(point.x, area.xMin, area.xMax), Mathf.Clamp(point.y, area.yMin, area.yMax));

        private void Begin(PointerDownEvent evt)
        {
            if (!selecting || pointer >= 0 || evt.button != 0 || image.image == null) return;
            pointer = evt.pointerId;
            origin = Limit(evt.localPosition, Picture());
            stage.CapturePointer(pointer);
            hint.style.display = DisplayStyle.None;
        }

        private Rect Box(Vector2 point, Rect area)
        {
            var end = Limit(point, area);
            return Rect.MinMaxRect(Mathf.Min(origin.x, end.x), Mathf.Min(origin.y, end.y),
                Mathf.Max(origin.x, end.x), Mathf.Max(origin.y, end.y));
        }

        private void Move(PointerMoveEvent evt)
        {
            if (pointer != evt.pointerId || pointer < 0 || image.image == null) return;
            Rect box = Box(evt.localPosition, Picture());
            frame.style.left = box.x;
            frame.style.top = box.y;
            frame.style.width = box.width;
            frame.style.height = box.height;
            frame.style.display = DisplayStyle.Flex;
        }

        private void End(PointerUpEvent evt)
        {
            if (pointer != evt.pointerId || pointer < 0 || image.image == null) return;
            Rect area = Picture();
            Rect box = Box(evt.localPosition, area);
            if (box.width < 18 || box.height < 18)
            {
                SetSelecting(true);
                return;
            }
            image.uv = new Rect((box.x - area.x) / area.width, (area.yMax - box.yMax) / area.height,
                box.width / area.width, box.height / area.height);
            image.MarkDirtyRepaint();
            cropped = true;
            SetSelecting(false);
        }
    }
}
