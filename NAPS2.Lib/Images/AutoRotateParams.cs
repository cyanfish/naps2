using NAPS2.Ocr;

namespace NAPS2.Images;

public class AutoRotateParams
{
    public OcrParams OcrParams { get; set; } = OcrParams.Empty;

    public int? ThumbnailSize { get; set; }
}
