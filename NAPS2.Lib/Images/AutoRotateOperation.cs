using NAPS2.Ocr;
using NAPS2.Scan;

namespace NAPS2.Images;

/// <summary>
/// Turns pages upright based on their text, and then deskews them. Pages without a clear orientation are left as is.
/// </summary>
public class AutoRotateOperation : OperationBase
{
    private readonly ScanningContext _scanningContext;

    public AutoRotateOperation(ScanningContext scanningContext)
    {
        _scanningContext = scanningContext;
        AllowCancel = true;
        AllowBackground = true;
    }

    public bool Start(UiImageList imageList, List<UiImage> images, AutoRotateParams autoRotateParams)
    {
        ProgressTitle = UiStrings.AutoRotateProgress;
        Status = new OperationStatus
        {
            StatusText = UiStrings.AutoRotating,
            MaxProgress = images.Count
        };

        RunAsync(async () =>
        {
            var beforeTransforms = new List<TransformState>();
            var afterTransforms = new List<TransformState>();
            var result = await Pipeline.For(images, CancelToken).StepParallel(async img =>
            {
                using var processedImage = img.GetClonedImage();
                var image = processedImage.Render();
                try
                {
                    CancelToken.ThrowIfCancellationRequested();
                    var before = img.TransformState;
                    var rotation = await AutoRotator.DetectRotation(
                        _scanningContext, image, autoRotateParams.OcrParams, CancelToken);
                    CancelToken.ThrowIfCancellationRequested();
                    if (rotation == null)
                    {
                        MarkCompleted();
                        return (before, after: before);
                    }
                    var rotateTransform = new RotationTransform(rotation.Value);
                    image = image.PerformTransform(rotateTransform);
                    var deskewTransform = Deskewer.GetDeskewTransform(image);
                    CancelToken.ThrowIfCancellationRequested();
                    image = image.PerformTransform(deskewTransform);
                    var thumbnail = autoRotateParams.ThumbnailSize.HasValue
                        ? image.PerformTransform(new ThumbnailTransform(autoRotateParams.ThumbnailSize.Value))
                        : null;
                    img.AddTransforms([rotateTransform, deskewTransform], thumbnail);
                    var after = img.TransformState;
                    MarkCompleted();
                    return (before, after);
                }
                finally
                {
                    image.Dispose();
                }
            }).Run(transformState =>
            {
                beforeTransforms.Add(transformState.before);
                afterTransforms.Add(transformState.after);
            });
            imageList.PushUndoElement(new TransformImagesUndoElement(images, beforeTransforms, afterTransforms));
            return result;
        });

        return true;
    }

    private void MarkCompleted()
    {
        lock (this)
        {
            Status.CurrentProgress += 1;
        }
        InvokeStatusChanged();
    }
}
