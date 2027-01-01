using Eto.Drawing;
using Eto.Forms;
using NAPS2.EtoForms.Layout;
using NAPS2.Images.Bitwise;

namespace NAPS2.EtoForms.Ui;

public class CropEditor : UnaryImageEditor
{
    private static Transform? _lastTransform;
    private static bool _lastCorrectPerspective;

    private const int HANDLE_WIDTH = 3;
    private const double HANDLE_LENGTH_RATIO = 0.07;
    private const int HANDLE_MIN_LENGTH = 30;
    private const int FREEFORM_MIN_SIZE = 10;
    private const int CORNERS_MIN_DISTANCE = 8;

    private readonly ColorScheme _colorScheme;
    private readonly Button _autoCrop = C.Button(UiStrings.AutoCrop);
    private readonly CheckBox _correctPerspective = new() { Text = UiStrings.CorrectPerspective };

    // TODO: Textboxes for direct editing

    // Mouse down location
    private PointF _mouseOrigin;

    // Crop amounts from each side as a fraction of the total image size (updated as the user drags)
    private float _cropL, _cropR, _cropT, _cropB;

    // Crop amounts from each side as pixels of the image to be cropped (updated on mouse up)
    private float _realL, _realR, _realT, _realB;

    // When correcting perspective, each corner of the crop area moves on its own. These are in pixels of the image to
    // be cropped (updated as the user drags).
    private Quad _corners;

    // The corners as they were on mouse down
    private Quad _cornersStart;

    // The crop handle currently being moved by the user
    private Handle _activeHandle;

    private bool _freeformAvailable;
    private bool _freeformActive;

    public CropEditor(Naps2Config config, UiImageList imageList, ThumbnailController thumbnailController,
        ColorScheme colorScheme, IIconProvider iconProvider) :
        base(config, imageList, thumbnailController)
    {
        Title = UiStrings.Crop;
        IconName = "transform_crop";
        HelpText = string.Format(UiStrings.CropHelp,
            EtoPlatform.Current.IsMac ? UiStrings.CommandKey : UiStrings.ControlKey,
            EtoPlatform.Current.IsMac ? UiStrings.OptionKey : UiStrings.AltKey,
            UiStrings.ShiftKey);

        _colorScheme = colorScheme;
        _autoCrop.Click += AutoCrop_Click;
    }

    protected override int ImagePadding => HANDLE_WIDTH;

    // The handle length is proportional to the window size
    private int HandleLength =>
        (int) Math.Max(Math.Round(Math.Min(ViewH, ViewW) * HANDLE_LENGTH_RATIO), HANDLE_MIN_LENGTH);

    private bool CorrectPerspective => _correctPerspective.IsChecked();

    // The corners of the (rectangular) crop area
    private Quad CropCorners => Quad.FromRect(_realL, _realT, RealImageWidth - _realR, RealImageHeight - _realB);

    protected override void OnInitialize()
    {
        base.OnInitialize();
        if (_lastTransform is CropTransform lastCrop && lastCrop.OriginalWidth == RealImageWidth &&
            lastCrop.OriginalHeight == RealImageHeight)
        {
            _realL = lastCrop.Left;
            _realR = lastCrop.Right;
            _realT = lastCrop.Top;
            _realB = lastCrop.Bottom;
            _cropL = _realL / RealImageWidth;
            _cropR = _realR / RealImageWidth;
            _cropT = _realT / RealImageHeight;
            _cropB = _realB / RealImageHeight;
        }
        _corners = _lastTransform is PerspectiveTransform lastPerspective &&
                   lastPerspective.OriginalWidth == RealImageWidth &&
                   lastPerspective.OriginalHeight == RealImageHeight
            ? lastPerspective.Corners
            : CropCorners;
        _cornersStart = _corners;
        _correctPerspective.Checked = _lastCorrectPerspective;
        _correctPerspective.CheckedChanged += CorrectPerspective_CheckedChanged;
    }

    protected override void Apply()
    {
        base.Apply();
        _lastTransform = Transforms.Single();
        _lastCorrectPerspective = CorrectPerspective;
    }

    protected override void Revert()
    {
        _cropT = _cropL = _cropB = _cropR = _realT = _realL = _realB = _realR = 0;
        _corners = _cornersStart = CropCorners;
        Invalidate();
    }

    protected override LayoutElement CreateControls() => L.Column(_correctPerspective, base.CreateControls());

    protected override LayoutElement CreateExtraButtons() => L.Row(base.CreateExtraButtons(), _autoCrop);

    private void CorrectPerspective_CheckedChanged(object? sender, EventArgs e)
    {
        if (CorrectPerspective)
        {
            _corners = _cornersStart = CropCorners;
        }
        else
        {
            // Go back to a rectangle, around the corners
            _cropL = (float) (_corners.Left / RealImageWidth).Clamp(0, 1);
            _cropR = (float) (1 - _corners.Right / RealImageWidth).Clamp(0, 1);
            _cropT = (float) (_corners.Top / RealImageHeight).Clamp(0, 1);
            _cropB = (float) (1 - _corners.Bottom / RealImageHeight).Clamp(0, 1);
            UpdateRealCoords();
        }
        Invalidate();
    }

    private void AutoCrop_Click(object? sender, EventArgs e)
    {
        // The working image is scaled down to the screen size, which is too low resolution for reliable detection, so
        // we use the original image instead
        using var imageToRender = Image.GetClonedImage();
        using var image = imageToRender.Render();
        var op = new EdgeDetectionImageOp();
        op.Perform(image);
        _cropL = op.Left / (float) image.Width;
        _cropR = op.Right / (float) image.Width;
        _cropT = op.Top / (float) image.Height;
        _cropB = op.Bottom / (float) image.Height;
        UpdateRealCoords();
        _corners = _cornersStart = CropCorners;
        Invalidate();
    }

    protected override IMemoryImage RenderPreview()
    {
        return WorkingImage!.Clone();
    }

    protected override List<Transform> Transforms
    {
        get
        {
            double left = _realL, right = _realR, top = _realT, bottom = _realB;
            if (CorrectPerspective)
            {
                var corners = _corners.Round();
                if (corners.IsValid(CORNERS_MIN_DISTANCE) && !corners.IsRectangle)
                {
                    return [PerspectiveTransform.FromCorners(corners, RealImageWidth, RealImageHeight)];
                }
                // A rectangle doesn't have any perspective to correct, so it's a normal crop
                left = corners.Left;
                right = RealImageWidth - corners.Right;
                top = corners.Top;
                bottom = RealImageHeight - corners.Bottom;
            }
            return
            [
                new CropTransform(
                    (int) Math.Round(left),
                    (int) Math.Round(right),
                    (int) Math.Round(top),
                    (int) Math.Round(bottom),
                    RealImageWidth,
                    RealImageHeight)
            ];
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool accelerate = e.Modifiers.HasFlag(Keys.Shift);
        bool moveOtherHandle = e.Modifiers.HasFlag(Application.Instance.CommonModifier);
        bool moveWhole = e.Modifiers.HasFlag(Keys.Alt);
        int d = accelerate ? 10 : 1;

        if (CorrectPerspective)
        {
            // The same as without perspective, where the handles that move are the sides between the corners
            var (handle, deltaX, deltaY) = e.Key switch
            {
                Keys.Up => (moveOtherHandle ? Handle.Top : Handle.Bottom, 0, -d),
                Keys.Down => (moveOtherHandle ? Handle.Top : Handle.Bottom, 0, d),
                Keys.Left => (moveOtherHandle ? Handle.Left : Handle.Right, -d, 0),
                Keys.Right => (moveOtherHandle ? Handle.Left : Handle.Right, d, 0),
                _ => (Handle.None, 0, 0)
            };
            if (handle != Handle.None)
            {
                MoveCorners(moveWhole ? Handle.Middle : handle, deltaX, deltaY);
                _cornersStart = _corners;
                Invalidate();
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Keys.Up)
        {
            if (moveWhole)
            {
                MoveWholeArea(0, -d);
            }
            else if (moveOtherHandle)
            {
                MoveCropTop(-d);
            }
            else
            {
                MoveCropBottom(-d);
            }
        }
        if (e.Key == Keys.Down)
        {
            if (moveWhole)
            {
                MoveWholeArea(0, d);
            }
            else if (moveOtherHandle)
            {
                MoveCropTop(d);
            }
            else
            {
                MoveCropBottom(d);
            }
        }
        if (e.Key == Keys.Left)
        {
            if (moveWhole)
            {
                MoveWholeArea(-d, 0);
            }
            else if (moveOtherHandle)
            {
                MoveCropLeft(-d);
            }
            else
            {
                MoveCropRight(-d);
            }
        }
        if (e.Key == Keys.Right)
        {
            if (moveWhole)
            {
                MoveWholeArea(d, 0);
            }
            else if (moveOtherHandle)
            {
                MoveCropLeft(d);
            }
            else
            {
                MoveCropRight(d);
            }
        }
        if (e.Key is Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            UpdateRealCoords();
            Invalidate();
            e.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _activeHandle = GetHandleUnderMouse(e);
        if (_activeHandle == Handle.None)
        {
            _freeformAvailable = true;
        }
        _mouseOrigin = e.Location;
        Invalidate();
    }

    private Handle GetHandleUnderMouse(MouseEventArgs e)
    {
        if (CorrectPerspective)
        {
            var corners = ViewCorners;
            (Handle handle, PointF location)[] handles =
            [
                (Handle.TopLeft, corners[0]),
                (Handle.TopRight, corners[1]),
                (Handle.BottomRight, corners[2]),
                (Handle.BottomLeft, corners[3]),
                (Handle.Top, (corners[0] + corners[1]) / 2),
                (Handle.Right, (corners[1] + corners[2]) / 2),
                (Handle.Bottom, (corners[2] + corners[3]) / 2),
                (Handle.Left, (corners[3] + corners[0]) / 2),
                (Handle.Middle, ToView(_corners.Center))
            ];
            var nearest = handles.MinBy(x => x.location.Distance(e.Location));
            // The user can click/drag the handle even if they miss a bit
            return nearest.location.Distance(e.Location) < HandleLength * 1.5 ? nearest.handle : Handle.None;
        }

        // We calculate the distance between the mouse and each handle side
        // The 0.1 offset is to provide a bit of affinity so that if the crop size is 0 (so all distances are the same),
        // you can still e.g. pick the top-left handle if you put the mouse a bit top-left of it.
        var t = ViewT + _realT * ViewH / RealImageHeight;
        var b = ViewB - _realB * ViewH / RealImageHeight;
        var l = ViewL + _realL * ViewW / RealImageWidth;
        var r = ViewR - _realR * ViewW / RealImageWidth;
        var dyT = Math.Abs(e.Location.Y - (t - 0.1f));
        var dyB = Math.Abs(e.Location.Y - (b + 0.1f));
        var dyM = Math.Abs(e.Location.Y - (t + b) / 2);
        var dxL = Math.Abs(e.Location.X - (l - 0.1f));
        var dxR = Math.Abs(e.Location.X - (r + 0.1f));
        var dxM = Math.Abs(e.Location.X - (l + r) / 2);
        var dxMin = Math.Min(Math.Min(dxL, dxR), dxM);
        var dyMin = Math.Min(Math.Min(dyT, dyB), dyM);
        // The user can click/drag the handle even if they miss a bit
        if (dxMin < HandleLength * 1.5 && dyMin < HandleLength * 1.5)
        {
            // ReSharper disable CompareOfFloatsByEqualityOperator
            if (dyT == dyMin && dxL == dxMin) return Handle.TopLeft;
            if (dyT == dyMin && dxR == dxMin) return Handle.TopRight;
            if (dyB == dyMin && dxL == dxMin) return Handle.BottomLeft;
            if (dyB == dyMin && dxR == dxMin) return Handle.BottomRight;
            if (dyT == dyMin && dxM == dxMin) return Handle.Top;
            if (dyM == dyMin && dxL == dxMin) return Handle.Left;
            if (dyB == dyMin && dxM == dxMin) return Handle.Bottom;
            if (dyM == dyMin && dxR == dxMin) return Handle.Right;
            if (dyM == dyMin && dxM == dxMin) return Handle.Middle;
        }
        return Handle.None;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        UpdateRealCoords();
        if (_freeformActive)
        {
            _corners = CropCorners;
        }
        _cornersStart = _corners;
        _activeHandle = Handle.None;
        _freeformAvailable = false;
        _freeformActive = false;
        Invalidate();
    }

    private void UpdateRealCoords()
    {
        _realT = _cropT * RealImageHeight;
        _realB = _cropB * RealImageHeight;
        _realL = _cropL * RealImageWidth;
        _realR = _cropR * RealImageWidth;
    }

    private void UpdateCrop(PointF mousePos)
    {
        var delta = mousePos - _mouseOrigin;
        if (_freeformActive)
        {
            var origin = _mouseOrigin - new PointF(ViewL, ViewT);
            var current = mousePos - new PointF(ViewL, ViewT);
            if (delta.Y > 0)
            {
                _cropT = (origin.Y / ViewH).Clamp(0, 1);
                _cropB = (1 - current.Y / ViewH).Clamp(0, 1);
            }
            else
            {
                _cropT = (current.Y / ViewH).Clamp(0, 1);
                _cropB = (1 - origin.Y / ViewH).Clamp(0, 1);
            }
            if (delta.X > 0)
            {
                _cropL = (origin.X / ViewW).Clamp(0, 1);
                _cropR = (1 - current.X / ViewW).Clamp(0, 1);
            }
            else
            {
                _cropL = (current.X / ViewW).Clamp(0, 1);
                _cropR = (1 - origin.X / ViewW).Clamp(0, 1);
            }
        }
        else if (CorrectPerspective)
        {
            if (_activeHandle != Handle.None)
            {
                MoveCorners(_activeHandle, delta.X, delta.Y);
            }
        }
        else
        {
            if (_activeHandle.HasFlag(Handle.Top))
            {
                MoveCropTop(delta.Y);
            }
            if (_activeHandle.HasFlag(Handle.Right))
            {
                MoveCropRight(delta.X);
            }
            if (_activeHandle.HasFlag(Handle.Bottom))
            {
                MoveCropBottom(delta.Y);
            }
            if (_activeHandle.HasFlag(Handle.Left))
            {
                MoveCropLeft(delta.X);
            }
            if (_activeHandle.HasFlag(Handle.Middle))
            {
                MoveWholeArea(delta.X, delta.Y);
            }
        }
    }

    private void MoveCorners(Handle handle, float deltaX, float deltaY)
    {
        // A side handle moves both of its corners
        var moved = _cornersStart.Move(
            handle is Handle.TopLeft or Handle.Top or Handle.Left or Handle.Middle,
            handle is Handle.TopRight or Handle.Top or Handle.Right or Handle.Middle,
            handle is Handle.BottomRight or Handle.Bottom or Handle.Right or Handle.Middle,
            handle is Handle.BottomLeft or Handle.Bottom or Handle.Left or Handle.Middle,
            deltaX * RealImageWidth / ViewW,
            deltaY * RealImageHeight / ViewH,
            RealImageWidth,
            RealImageHeight);
        // The corners have to stay those of a page (with no dent and not too close together), so a corner stops when
        // it can't go any further. If they aren't to begin with (e.g. the crop area was empty), anything goes.
        if (moved.IsValid(CORNERS_MIN_DISTANCE) || !_corners.IsValid(CORNERS_MIN_DISTANCE))
        {
            _corners = moved;
        }
    }

    private PointF ToView(QuadPoint point) => new(
        ViewL + (float) (point.X * ViewW / RealImageWidth),
        ViewT + (float) (point.Y * ViewH / RealImageHeight));

    private PointF[] ViewCorners =>
    [
        ToView(_corners.TopLeft), ToView(_corners.TopRight), ToView(_corners.BottomRight), ToView(_corners.BottomLeft)
    ];

    private void MoveWholeArea(float deltaX, float deltaY)
    {
        // We move one handle, then make the other handle match.
        // Compared to moving both handles independently, this ensures the overall crop size doesn't change once
        // we hit the end of the image.
        float ySum = _cropB + _cropT;
        float xSum = _cropL + _cropR;
        if (deltaY < 0)
        {
            MoveCropTop(deltaY);
            _cropB = ySum - _cropT;
        }
        else if (deltaY > 0)
        {
            MoveCropBottom(deltaY);
            _cropT = ySum - _cropB;
        }
        if (deltaX < 0)
        {
            MoveCropLeft(deltaX);
            _cropR = xSum - _cropL;
        }
        else if (deltaX > 0)
        {
            MoveCropRight(deltaX);
            _cropL = xSum - _cropR;
        }
    }

    private void MoveCropTop(float deltaY)
    {
        _cropT = (_realT / RealImageHeight + deltaY / ViewH).Clamp(0, 1 - _cropB);
    }

    private void MoveCropRight(float deltaX)
    {
        _cropR = (_realR / RealImageWidth - deltaX / ViewW).Clamp(0, 1 - _cropL);
    }

    private void MoveCropBottom(float deltaY)
    {
        _cropB = (_realB / RealImageHeight - deltaY / ViewH).Clamp(0, 1 - _cropT);
    }

    private void MoveCropLeft(float deltaX)
    {
        _cropL = (_realL / RealImageWidth + deltaX / ViewW).Clamp(0, 1 - _cropR);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = _freeformAvailable || (_activeHandle == Handle.None && GetHandleUnderMouse(e) == Handle.None)
            ? Cursors.Crosshair
            : Cursors.Pointer;
        if (_freeformAvailable && (Math.Abs(e.Location.Y - _mouseOrigin.Y) > FREEFORM_MIN_SIZE ||
                                   Math.Abs(e.Location.X - _mouseOrigin.X) > FREEFORM_MIN_SIZE))
        {
            _freeformActive = true;
        }
        UpdateCrop(e.Location);
        Invalidate();
    }

    protected override void PaintOverlay(object? sender, PaintEventArgs e)
    {
        if (ViewW == 0 || ViewH == 0)
        {
            return;
        }
        if (CorrectPerspective && !_freeformActive)
        {
            PaintCorners(e);
            return;
        }

        var offsetL = _cropL * ViewW;
        var offsetT = _cropT * ViewH;
        var offsetR = _cropR * ViewW;
        var offsetB = _cropB * ViewH;
        var fillColor = new Color(0.3f, 0.3f, 0.3f, 0.5f);
        var handlePen = new Pen(_colorScheme.CropColor, HANDLE_WIDTH);

        // Fade out the cropped-out portions of the image, as one shape so there are no seams where separate fills
        // would meet
        using var fade = new GraphicsPath { FillMode = FillMode.Alternate };
        fade.AddRectangle(ViewL, ViewT, ViewW, ViewH);
        fade.AddRectangle(ViewL + offsetL, ViewT + offsetT, ViewW - offsetL - offsetR, ViewH - offsetT - offsetB);
        e.Graphics.FillPath(fillColor, fade);

        var x1 = ViewL + offsetL - HANDLE_WIDTH / 2f;
        var y1 = ViewT + offsetT - HANDLE_WIDTH / 2f;
        var x2 = ViewR - offsetR + HANDLE_WIDTH / 2f - 0.5f;
        var y2 = ViewB - offsetB + HANDLE_WIDTH / 2f - 0.5f;
        var xMid = (x1 + x2) / 2;
        var yMid = (y1 + y2) / 2;

        // For a small crop selection, we shrink the handles so they don't overlap
        var xHandleLen = Math.Min(HandleLength, (x2 - x1) / 5);
        var yHandleLen = Math.Min(HandleLength, (y2 - y1) / 5);
        var midHandleLen = Math.Min(xHandleLen, yHandleLen) / 3;

        if (_freeformActive)
        {
            // Draw border
            e.Graphics.DrawRectangle(new Pen(_colorScheme.CropColor), x1, y1, x2 - x1 - 1, y2 - y1 - 1);
        }
        else
        {
            // Draw corner handles
            e.Graphics.DrawLines(handlePen,
                new PointF(x1, y1 + yHandleLen),
                new PointF(x1, y1),
                new PointF(x1 + xHandleLen, y1));
            e.Graphics.DrawLines(handlePen,
                new PointF(x1, y2 - yHandleLen),
                new PointF(x1, y2),
                new PointF(x1 + xHandleLen, y2));
            e.Graphics.DrawLines(handlePen,
                new PointF(x2, y1 + yHandleLen),
                new PointF(x2, y1),
                new PointF(x2 - xHandleLen, y1));
            e.Graphics.DrawLines(handlePen,
                new PointF(x2, y2 - yHandleLen),
                new PointF(x2, y2),
                new PointF(x2 - xHandleLen, y2));

            // Draw edge handles
            e.Graphics.DrawLine(handlePen, x1, yMid - yHandleLen / 2f, x1, yMid + yHandleLen / 2f);
            e.Graphics.DrawLine(handlePen, x2, yMid - yHandleLen / 2f, x2, yMid + yHandleLen / 2f);
            e.Graphics.DrawLine(handlePen, xMid - xHandleLen / 2f, y1, xMid + xHandleLen / 2f, y1);
            e.Graphics.DrawLine(handlePen, xMid - xHandleLen / 2f, y2, xMid + xHandleLen / 2f, y2);

            // Draw middle handle
            e.Graphics.DrawLine(handlePen, xMid, yMid - midHandleLen / 2f, xMid, yMid + midHandleLen / 2f);
            e.Graphics.DrawLine(handlePen, xMid - midHandleLen / 2f, yMid, xMid + midHandleLen / 2f, yMid);
        }
    }

    private void PaintCorners(PaintEventArgs e)
    {
        var corners = ViewCorners;
        var fillColor = new Color(0.3f, 0.3f, 0.3f, 0.5f);
        var handlePen = new Pen(_colorScheme.CropColor, HANDLE_WIDTH);

        // Fade out the cropped-out portions of the image
        using var fade = new GraphicsPath { FillMode = FillMode.Alternate };
        fade.AddRectangle(ViewL, ViewT, ViewW, ViewH);
        fade.StartFigure();
        fade.AddLines(corners);
        fade.CloseFigure();
        e.Graphics.FillPath(fillColor, fade);

        // Draw the sides too, as they have to be lined up with the sides of the page
        e.Graphics.DrawPolygon(new Pen(_colorScheme.CropColor), corners);

        float midHandleLen = HandleLength;
        for (int i = 0; i < 4; i++)
        {
            var corner = corners[i];
            var previous = corners[(i + 3) % 4];
            var next = corners[(i + 1) % 4];
            // For a small crop selection, we shrink the handles so they don't overlap
            var previousHandleLen = Math.Min(HandleLength, corner.Distance(previous) / 5);
            var nextHandleLen = Math.Min(HandleLength, corner.Distance(next) / 5);
            midHandleLen = Math.Min(midHandleLen, nextHandleLen);

            // Draw corner handle
            e.Graphics.DrawLines(handlePen,
                Towards(corner, previous, previousHandleLen),
                corner,
                Towards(corner, next, nextHandleLen));

            // Draw edge handle
            var edgeMid = (corner + next) / 2;
            e.Graphics.DrawLine(handlePen,
                Towards(edgeMid, corner, nextHandleLen / 2),
                Towards(edgeMid, next, nextHandleLen / 2));
        }

        // Draw middle handle
        var mid = ToView(_corners.Center);
        midHandleLen /= 3;
        e.Graphics.DrawLine(handlePen, mid.X, mid.Y - midHandleLen / 2f, mid.X, mid.Y + midHandleLen / 2f);
        e.Graphics.DrawLine(handlePen, mid.X - midHandleLen / 2f, mid.Y, mid.X + midHandleLen / 2f, mid.Y);
    }

    private static PointF Towards(PointF from, PointF to, float distance)
    {
        var length = from.Distance(to);
        return length > 0 ? from + (to - from) * (distance / length) : from;
    }

    [Flags]
    private enum Handle
    {
        None = 0,
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8,
        Middle = 16,
        TopLeft = Top | Left,
        TopRight = Top | Right,
        BottomLeft = Bottom | Left,
        BottomRight = Bottom | Right
    }
}