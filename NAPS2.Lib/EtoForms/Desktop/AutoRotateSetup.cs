using NAPS2.EtoForms.Ui;
using NAPS2.Ocr;

namespace NAPS2.EtoForms.Desktop;

/// <summary>
/// Makes sure there's an OCR language installed, as auto-rotate needs to read the text on the page.
/// </summary>
public class AutoRotateSetup
{
    private readonly IFormFactory _formFactory;
    private readonly TesseractLanguageManager _tesseractLanguageManager;

    public AutoRotateSetup(IFormFactory formFactory, TesseractLanguageManager tesseractLanguageManager)
    {
        _formFactory = formFactory;
        _tesseractLanguageManager = tesseractLanguageManager;
    }

    public bool EnsureLanguageInstalled()
    {
        if (!_tesseractLanguageManager.InstalledLanguages.Any())
        {
            _formFactory.Create<OcrDownloadForm>().ShowModal();
        }
        return _tesseractLanguageManager.InstalledLanguages.Any();
    }
}
