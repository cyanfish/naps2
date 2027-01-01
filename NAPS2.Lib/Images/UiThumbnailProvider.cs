using NAPS2.EtoForms;
using NAPS2.ImportExport;

namespace NAPS2.Images;

/// <summary>
/// Gets the actual thumbnail image to be shown in the UI. This might be a placeholder hourglass indicator if the
/// real thumbnail isn't available yet, or an overlaid hourglass if it's out of date.
/// </summary>
public class UiThumbnailProvider
{
    private readonly ImageContext _imageContext;
    private readonly ColorScheme _colorScheme;

    public UiThumbnailProvider(ImageContext imageContext, ColorScheme colorScheme)
    {
        _imageContext = imageContext;
        _colorScheme = colorScheme;
    }

    public IMemoryImage GetThumbnail(UiImage img, int thumbnailSize)
    {
        lock (img)
        {
            var thumb = img.GetThumbnailClone();
            if (thumb == null)
            {
                return RenderPlaceholder(img, thumbnailSize);
            }
            if (img.IsThumbnailStale)
            {
                thumb = EtoPlatform.Current.DrawHourglass(thumb);
            }
            return thumb;
        }
    }

    private IMemoryImage RenderPlaceholder(UiImage img, int thumbnailSize)
    {
        int width = thumbnailSize, height = thumbnailSize;
        if (GetEstimatedSize(img.GetImageWeakReference().ProcessedImage) is var (imageWidth, imageHeight))
        {
            (_, _, width, height) = new ThumbnailTransform(thumbnailSize).GetDrawRect(imageWidth, imageHeight);
        }
        var placeholder = _imageContext.Create(width, height, ImagePixelFormat.RGB24);
        placeholder.Fill(_colorScheme.BackgroundColor);
        return EtoPlatform.Current.DrawHourglass(placeholder);
    }

    private (int width, int height)? GetEstimatedSize(ProcessedImage image)
    {
        // The header is preferred as a scanned image's page size is only what was requested from the scanner
        var headerSize = image.Storage is ImageFileStorage fileStorage
            ? ReadSizeFromHeader(fileStorage.FullPath)
            : null;
        var size = headerSize ?? GetPageSizeDimensions(image.Metadata.PageSize);
        return size is var (width, height)
            ? ApplyTransforms(width, height, image.TransformState.Transforms)
            : null;
    }

    private static (int width, int height)? GetPageSizeDimensions(PageSize? pageSize)
    {
        // Only the aspect ratio matters, so any resolution works
        return pageSize is { WidthInInches: > 0, HeightInInches: > 0 }
            ? ((int) Math.Round(pageSize.WidthInInches * 1000), (int) Math.Round(pageSize.HeightInInches * 1000))
            : null;
    }

    internal static (int width, int height)? ReadSizeFromHeader(string path)
    {
        var format = ImageContext.GetFileFormatFromExtension(path);
        if (format is not (ImageFileFormat.Png or ImageFileFormat.Jpeg))
        {
            return null;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (format == ImageFileFormat.Png)
            {
                var png = PngFormatHelper.ReadHeader(stream);
                return png is { Width: > 0, Height: > 0 } ? (png.Width, png.Height) : null;
            }
            var jpeg = JpegFormatHelper.ReadHeader(stream);
            return jpeg is { Width: > 0, Height: > 0 } ? (jpeg.Width, jpeg.Height) : null;
        }
        catch (Exception ex)
        {
            Log.ErrorException("Error reading image header", ex);
            return null;
        }
    }

    internal static (int width, int height) ApplyTransforms(int width, int height, IEnumerable<Transform> transforms)
    {
        foreach (var transform in transforms)
        {
            switch (transform)
            {
                case RotationTransform { Angle: > 45 and < 135 or > 225 and < 315 }:
                    (width, height) = (height, width);
                    break;
                case CropTransform crop:
                    double xScale = width / (double) (crop.OriginalWidth ?? width);
                    double yScale = height / (double) (crop.OriginalHeight ?? height);
                    width = Math.Max(width - (int) Math.Round((crop.Left + crop.Right) * xScale), 1);
                    height = Math.Max(height - (int) Math.Round((crop.Top + crop.Bottom) * yScale), 1);
                    break;
                case PerspectiveTransform { IsNull: false } perspective:
                    (_, width, height) = perspective.ScaleTo(width, height);
                    break;
                case ScaleTransform scale:
                    width = (int) Math.Max(Math.Round(width * scale.ScaleFactor), 1);
                    height = (int) Math.Max(Math.Round(height * scale.ScaleFactor), 1);
                    break;
                case ResizeTransform resize:
                    (width, height) = (resize.Width, resize.Height);
                    break;
            }
        }
        return (width, height);
    }
}
