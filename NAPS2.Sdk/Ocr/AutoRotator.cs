using System.Threading;
using NAPS2.Scan;

namespace NAPS2.Ocr;

/// <summary>
/// Detects the orientation of a page by checking which way up its text can be read.
/// </summary>
internal static class AutoRotator
{
    // Conceptually, this works like this:
    //
    // 1. Run OCR on the page as is and upside down. If the page is sideways, Tesseract can still read it when it's
    // turned 90 degrees clockwise (but not counter-clockwise), so this covers all four orientations.
    // 2. Count the letters in words that were recognized with a high confidence. Upside-down text produces some too, but
    // far fewer (in tests, the correct orientation had at least 5x as many).
    // 3. If neither orientation is clearly better, or there's very little text, the orientation is unknown.
    // 4. Otherwise, check if the page is sideways. If so, the words are higher than wide.

    private const double MIN_WORD_CONFIDENCE = 70;
    private const int MIN_LETTERS = 50;
    private const int MIN_RATIO = 3;

    /// <summary>
    /// Gets the clockwise rotation (0, 90, 180, or 270 degrees) that makes the image upright, or null if it's unknown.
    /// </summary>
    public static async Task<int?> DetectRotation(ScanningContext scanningContext, IMemoryImage image,
        OcrParams ocrParams, CancellationToken cancelToken = default)
    {
        var engine = scanningContext.OcrEngine;
        if (engine == null || string.IsNullOrEmpty(ocrParams.LanguageCode))
        {
            return null;
        }

        async Task<OcrResult?> RunOcr(IMemoryImage imageToRead)
        {
            var path = scanningContext.SaveToTempFile(imageToRead);
            try
            {
                return await engine.ProcessImage(scanningContext, path, ocrParams, cancelToken).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(path);
            }
        }

        using var flipped = image.Copy().PerformTransform(new RotationTransform(180));
        var results = await Task.WhenAll(RunOcr(image), RunOcr(flipped)).ConfigureAwait(false);
        return GetRotation(results[0], results[1]);
    }

    internal static int? GetRotation(OcrResult? asIs, OcrResult? upsideDown)
    {
        if (asIs == null || upsideDown == null)
        {
            return null;
        }
        var (letters, sidewaysLetters) = CountLetters(asIs);
        var (flippedLetters, flippedSidewaysLetters) = CountLetters(upsideDown);
        if (Math.Max(letters, flippedLetters) < MIN_LETTERS ||
            Math.Max(letters, flippedLetters) < MIN_RATIO * Math.Min(letters, flippedLetters))
        {
            return null;
        }
        bool isFlipped = flippedLetters > letters;
        bool isSideways = isFlipped
            ? flippedSidewaysLetters * 2 > flippedLetters
            : sidewaysLetters * 2 > letters;
        return (isFlipped, isSideways) switch
        {
            (false, false) => 0,
            (true, true) => 90,
            (true, false) => 180,
            (false, true) => 270
        };
    }

    private static (int total, int sideways) CountLetters(OcrResult result)
    {
        int total = 0;
        int sideways = 0;
        foreach (var word in result.Words.Where(x => x.Confidence >= MIN_WORD_CONFIDENCE))
        {
            int letters = word.Text.Count(char.IsLetterOrDigit);
            // Single letters are often misrecognized lines or specks, and their shape doesn't tell the direction
            if (letters < 2) continue;
            total += letters;
            if (word.Bounds.h > word.Bounds.w)
            {
                sideways += letters;
            }
        }
        return (total, sideways);
    }
}
