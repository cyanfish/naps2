using NAPS2.Images.Bitwise;

namespace NAPS2.Sdk.Tests.Images;

/// <summary>
/// A simple model of a camera that takes photos of a page, to test perspective correction against. The page is in
/// front of the lens, filling most of the photo, and it can be tilted and turned.
/// </summary>
internal class TestCamera
{
    private const double FILL = 0.7;

    private readonly int _width;
    private readonly int _height;
    private readonly double _focalLength;

    /// <param name="width">The width of the photos in pixels.</param>
    /// <param name="height">The height of the photos in pixels.</param>
    /// <param name="focalLength">The focal length of the lens, as a fraction of the long side of the photos.</param>
    public TestCamera(int width, int height, double focalLength)
    {
        _width = width;
        _height = height;
        _focalLength = focalLength * Math.Max(width, height);
    }

    /// <summary>
    /// Gets the corners of a page on the photo.
    /// </summary>
    /// <param name="pageWidth">The width of the page (in any unit).</param>
    /// <param name="pageHeight">The height of the page.</param>
    /// <param name="tiltX">The angle in radians that the bottom of the page is tilted away from the camera.</param>
    /// <param name="tiltY">The angle in radians that the left of the page is tilted away from the camera.</param>
    /// <param name="turn">The angle in radians that the page is turned clockwise.</param>
    public Quad Project(double pageWidth, double pageHeight, double tiltX, double tiltY, double turn)
    {
        var page = new Page(this, pageWidth, pageHeight, tiltX, tiltY, turn);
        return new Quad(
            page.ToPhoto(0, 0), page.ToPhoto(pageWidth, 0),
            page.ToPhoto(pageWidth, pageHeight), page.ToPhoto(0, pageHeight));
    }

    /// <summary>
    /// Takes a photo of an image, as if it's a page lying on a background of the given color.
    /// </summary>
    public IMemoryImage Photograph(IMemoryImage image, double tiltX, double tiltY, double turn, Rgb background)
    {
        var page = new Page(this, image.Width, image.Height, tiltX, tiltY, turn);
        var pagePixels = new byte[image.Width * image.Height * 3];
        var pageInfo = new PixelInfo(image.Width, image.Height, SubPixelType.Rgb);
        new CopyBitwiseImageOp().Perform(image, pagePixels, pageInfo);

        var pixels = new byte[_width * _height * 3];
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                var (pageX, pageY) = page.FromPhoto(x + 0.5, y + 0.5);
                var color = pageX >= 0 && pageY >= 0 && pageX <= image.Width && pageY <= image.Height
                    ? Sample(pagePixels, image.Width, image.Height, pageX, pageY)
                    : background;
                pixels[(y * _width + x) * 3] = (byte) color.r;
                pixels[(y * _width + x) * 3 + 1] = (byte) color.g;
                pixels[(y * _width + x) * 3 + 2] = (byte) color.b;
            }
        }

        var photo = image.ImageContext.Create(_width, _height, ImagePixelFormat.RGB24);
        photo.SetResolution(image.HorizontalResolution, image.VerticalResolution);
        new CopyBitwiseImageOp().Perform(pixels, new PixelInfo(_width, _height, SubPixelType.Rgb), photo);
        return photo;
    }

    // Bilinear interpolation
    private static Rgb Sample(byte[] pixels, int width, int height, double x, double y)
    {
        int x0 = (int) Math.Floor(x - 0.5), y0 = (int) Math.Floor(y - 0.5);
        double fx = x - 0.5 - x0, fy = y - 0.5 - y0;
        double Channel(int c)
        {
            double At(int px, int py) =>
                pixels[(Math.Min(Math.Max(py, 0), height - 1) * width + Math.Min(Math.Max(px, 0), width - 1)) * 3 + c];
            return (At(x0, y0) * (1 - fx) + At(x0 + 1, y0) * fx) * (1 - fy) +
                   (At(x0, y0 + 1) * (1 - fx) + At(x0 + 1, y0 + 1) * fx) * fy;
        }
        return ((int) Math.Round(Channel(0)), (int) Math.Round(Channel(1)), (int) Math.Round(Channel(2)));
    }

    /// <summary>
    /// A page in front of the camera. The camera is at the origin and looks along the Z axis.
    /// </summary>
    private class Page
    {
        private readonly TestCamera _camera;
        private readonly double _width;
        private readonly double _height;
        // The middle of the page, and the directions of its width and height
        private readonly (double X, double Y, double Z) _middle;
        private readonly (double X, double Y, double Z) _right;
        private readonly (double X, double Y, double Z) _down;

        public Page(TestCamera camera, double width, double height, double tiltX, double tiltY, double turn)
        {
            _camera = camera;
            _width = width;
            _height = height;
            // Far enough away for the page to fit in the photo
            double distance = camera._focalLength / FILL * Math.Max(width / camera._width, height / camera._height);
            _middle = (0, 0, distance);
            _right = Rotate((1, 0, 0), tiltX, tiltY, turn);
            _down = Rotate((0, 1, 0), tiltX, tiltY, turn);
        }

        private static (double, double, double) Rotate((double X, double Y, double Z) v, double tiltX, double tiltY,
            double turn)
        {
            // Turn in the plane of the page, then tilt around the X axis, then around the Y axis
            (double x, double y, double z) = (
                v.X * Math.Cos(turn) - v.Y * Math.Sin(turn),
                v.X * Math.Sin(turn) + v.Y * Math.Cos(turn),
                v.Z);
            (y, z) = (y * Math.Cos(tiltX) - z * Math.Sin(tiltX), y * Math.Sin(tiltX) + z * Math.Cos(tiltX));
            (x, z) = (x * Math.Cos(tiltY) + z * Math.Sin(tiltY), z * Math.Cos(tiltY) - x * Math.Sin(tiltY));
            return (x, y, z);
        }

        /// <summary>
        /// Gets where a place on the page (from its top left) is on the photo.
        /// </summary>
        public QuadPoint ToPhoto(double pageX, double pageY)
        {
            double s = pageX - _width / 2, t = pageY - _height / 2;
            double x = _middle.X + s * _right.X + t * _down.X;
            double y = _middle.Y + s * _right.Y + t * _down.Y;
            double z = _middle.Z + s * _right.Z + t * _down.Z;
            return new QuadPoint(
                _camera._width / 2.0 + _camera._focalLength * x / z,
                _camera._height / 2.0 + _camera._focalLength * y / z);
        }

        /// <summary>
        /// Gets the place on the page (from its top left) that's seen at a place on the photo, by following the ray of
        /// light back to where it hits the page.
        /// </summary>
        public (double X, double Y) FromPhoto(double photoX, double photoY)
        {
            (double X, double Y, double Z) ray =
                (photoX - _camera._width / 2.0, photoY - _camera._height / 2.0, _camera._focalLength);
            (double X, double Y, double Z) normal = (
                _right.Y * _down.Z - _right.Z * _down.Y,
                _right.Z * _down.X - _right.X * _down.Z,
                _right.X * _down.Y - _right.Y * _down.X);
            double distance = (_middle.X * normal.X + _middle.Y * normal.Y + _middle.Z * normal.Z) /
                              (ray.X * normal.X + ray.Y * normal.Y + ray.Z * normal.Z);
            double x = ray.X * distance - _middle.X;
            double y = ray.Y * distance - _middle.Y;
            double z = ray.Z * distance - _middle.Z;
            return (
                x * _right.X + y * _right.Y + z * _right.Z + _width / 2,
                x * _down.X + y * _down.Y + z * _down.Z + _height / 2);
        }
    }
}
