using System.Diagnostics.CodeAnalysis;
using ZXing.Common;

namespace NAPS2.Scan;

/// <summary>
/// Options for detecting barcodes using ZXing.
/// </summary>
public class BarcodeDetectionOptions
{
    public bool DetectBarcodes { get; set; }

    public bool PatchTOnly { get; set; }

    public DecodingOptions? ZXingOptions
    {
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties |
                           DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(DecodingOptions))]
        get;
        set;
    }
}
