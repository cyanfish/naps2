using System.Reflection;
using Eto;
using Eto.Drawing;
using Eto.Forms;
using Eto.GtkSharp;
using Eto.GtkSharp.Drawing;
using NAPS2.EtoForms.Ui;
using NAPS2.EtoForms.Widgets;
using NAPS2.Images.Gtk;
using NAPS2.Platform.Linux;
using GTK = Gtk;

namespace NAPS2.EtoForms.Gtk;

public class GtkEtoPlatform : EtoPlatform
{
    // TODO: Can we determine this dynamically? Tried container.GetAllocatedSize.Left/Top which works on LxQT but not Gnome
    private const int X_OFF = 2;
    private const int Y_OFF = 2;

    public override bool IsGtk => true;

    // Qt-based desktops put OK first, GTK-based ones put Cancel first. XDG_CURRENT_DESKTOP is a colon-separated list
    // of the names registered in the freedesktop.org menu spec (e.g. "ubuntu:GNOME").
    public override DialogButtonOrder ButtonOrder =>
        (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':')
            .Any(x => x is "KDE" or "LXQt" or "TDE")
            ? DialogButtonOrder.PrimarySecondaryClose
            : DialogButtonOrder.SecondaryClosePrimary;

    public override IIconProvider IconProvider { get; } = new LucideIconProvider(new DefaultIconProvider());
    public override IDarkModeProvider DarkModeProvider { get; } = new GtkDarkModeProvider();

    public override void StartPreloading()
    {
        base.StartPreloading();
        GtkSharpPreloader.Start();
    }

    public override Application CreateApplicationCore()
    {
        GtkSharpPreloader.Wait();
        var application = new Application(Platforms.Gtk);
        LinuxApplicationMetadata.Set();
        application.Initialized += (_, _) =>
        {
            SetSystemTheme();
            // Hack to force Eto to use normal title bars for dialogs
            var type = Type.GetType("Eto.GtkSharp.Helper, Eto.Gtk");
            var prop = type!.GetField("UseHeaderBar", BindingFlags.Public | BindingFlags.Static);
            prop!.SetValue(null, false);
        };
        return application;
    }

    public override void SetSystemTheme()
    {
        PlatformCompat.System.SetEnv("GTK_THEME", "Adwaita:" + (ColorScheme.DarkMode ? "dark" : "light"));
        GTK.Settings.GetForScreen(Gdk.Screen.Default).ApplicationPreferDarkTheme = ColorScheme.DarkMode;
    }

    public override void ConfigureFileDialog(CommonDialog fileDialog)
    {
        // Set the parent form, which is necessary for portals to behave properly
        var parent = GTK.Window.ListToplevels().FirstOrDefault(w => w.IsActive)
                     ?? (GTK.Window?) Application.Instance.MainForm?.ControlObject;
        if (parent != null && fileDialog.ControlObject is GTK.FileChooserNative dialog)
        {
            LinuxInterop.gtk_native_dialog_set_transient_for(dialog.Handle, parent.Handle);
        }
    }

    public override IListView<T> CreateListView<T>(ListViewBehavior<T> behavior) =>
        new GtkListView<T>(behavior);

    public override ISettingsNavigator CreateSettingsNavigator() => new GtkSettingsNavigator();

    public override int IconButtonSize => 34;
    public override int CompactIconButtonSize => 30;

    public override void ConfigureImageButton(Button button, ButtonFlags flags)
    {
        if (button.ImagePosition == ButtonImagePosition.Overlay)
        {
            // Eto's default minimum size is meant for text buttons and makes icon-only buttons much wider than needed
            button.MinimumSize = Size.Empty;
            button.ToNative().StyleContext.AddClass("icon-button");
            if (flags.HasFlag(ButtonFlags.Compact))
            {
                button.ToNative().StyleContext.AddClass("compact");
            }
        }
        AttachIconDependency(button, _ => button.ScaleImage());
    }

    public override Bitmap ToBitmap(IMemoryImage image)
    {
        var pixbuf = ((GtkImage) image).Pixbuf.Copy();
        return new Bitmap(new BitmapHandler(pixbuf));
    }

    public override IMemoryImage FromBitmap(Bitmap bitmap)
    {
        return new GtkImage(bitmap.ToGdk());
    }

    public override void SetClipboardImage(Clipboard clipboard, ProcessedImage processedImage, IMemoryImage memoryImage)
    {
        // We deliberately don't dispose the image here as otherwise Gtk gives errors on paste.
        // Presumably it assumes the application will keep the Pixbuf around
        // (while on Windows/Mac we can just dispose right away).
        clipboard.Image = memoryImage.ToEtoImage();
    }

    public override IMemoryImage DrawHourglass(IMemoryImage image)
    {
        // TODO
        return image;
    }

    public override void SetFrame(Control container, Control control, Point location, Size size, bool inOverlay)
    {
        var overlay = container.ToNative() as GTK.Overlay;
        var panel = container.ToNative() as GTK.Fixed;
        var widget = control.ToNative();
        var parent = overlay?.Parent ?? panel?.Parent.Parent;
        int xOff = 0;
        int yOff = 0;
        if (parent is GTK.Alignment)
        {
            // Top-level container, so we offset
            xOff = X_OFF;
            yOff = Y_OFF;
        }
        int x = Math.Max(location.X - xOff, 0);
        int y = Math.Max(location.Y - yOff, 0);
        int width = Math.Max(size.Width, 0);
        int height = Math.Max(size.Height, 0);
        if (overlay != null)
        {
            // TODO: Ideally we would use GetChildPosition instead of margin but that signal is not firing, not sure why
            widget.MarginTop = y;
            widget.MarginStart = x;
        }
        if (panel != null)
        {
            if (widget.Parent != panel) throw new InvalidOperationException("Invalid parent");
            panel.Move(widget, x, y);
        }
        widget.SetSizeRequest(width, height);
        if (widget is GTK.Overlay childOverlay)
        {
            var childPanel = (GTK.Fixed) childOverlay.Child;
            childPanel.SetSizeRequest(width, height);
        }
    }

    public override Control CreateContainer() => new GTK.Fixed().AsEto();

    public override void AddToContainer(Control container, Control control, bool inOverlay)
    {
        var overlay = container.ToNative() as GTK.Overlay;
        var panel = container.ToNative() as GTK.Fixed;
        var widget = control.ToNative();
        if (overlay != null)
        {
            overlay.AddOverlay(widget);
            widget.Halign = GTK.Align.Start;
            widget.Valign = GTK.Align.Start;
        }
        if (panel != null)
        {
            panel.Add(widget);
        }
        widget.ShowAll();
    }

    public override Control? MaybeCreateOverlayContainer()
    {
        var overlay = new GTK.Overlay();
        var panel = new GTK.Fixed();
        overlay.Child = panel;
        return overlay.AsEto();
    }

    public override Control? GetOverlayContainer(Control? container, bool inOverlay)
    {
        var overlay = (GTK.Overlay) container.ToNative();
        return inOverlay ? overlay.AsEto() : overlay.Child.AsEto();
    }

    public override void RemoveFromContainer(Control container, Control control)
    {
        var overlay = container.ToNative() as GTK.Overlay;
        var panel = container.ToNative() as GTK.Fixed;
        var widget = control.ToNative();
        overlay?.Remove(widget);
        panel?.Remove(widget);
        widget.Unrealize();
    }

    public override Control CreateScrollContainer()
    {
        var scrolledWindow = new GTK.ScrolledWindow { OverlayScrolling = false };
        // External = no horizontal scrollbar, and the content width doesn't affect the scrolled window's size request
        scrolledWindow.SetPolicy(GTK.PolicyType.External, GTK.PolicyType.Automatic);
        var viewport = new GTK.Viewport { ShadowType = GTK.ShadowType.None };
        var panel = new GTK.Fixed();
        // Scroll focused controls into view
        panel.FocusVadjustment = scrolledWindow.Vadjustment;
        viewport.Add(panel);
        scrolledWindow.Add(viewport);
        return scrolledWindow.AsEto();
    }

    public override Control GetScrollContentContainer(Control scrollContainer)
    {
        var scrolledWindow = (GTK.ScrolledWindow) scrollContainer.ToNative();
        return ((GTK.Viewport) scrolledWindow.Child).Child.AsEto();
    }

    public override void SetScrollContentSize(Control scrollContainer, Size size)
    {
        GetScrollContentContainer(scrollContainer).ToNative().SetSizeRequest(size.Width, size.Height);
    }

    public override int GetVerticalScrollBarWidth(Control scrollContainer)
    {
        var scrolledWindow = (GTK.ScrolledWindow) scrollContainer.ToNative();
        scrolledWindow.VScrollbar.GetPreferredWidth(out _, out var scrollbarWidth);
        var spacing = Convert.ToInt32(scrolledWindow.StyleGetProperty("scrollbar-spacing"));
        return scrollbarWidth + spacing;
    }

    public override void SetContainerSize(Window _window, Control container, Size size, int padding)
    {
        var native = (GTK.Fixed) container.ToNative();
        if (!_window.Resizable)
        {
            // This ensures the window has the appropriate margins, otherwise with resizable=false it changes to fit
            // the contents
            native.MarginBottom = padding - Y_OFF;
            native.MarginEnd = padding - X_OFF;
        }
    }

    public override Size GetFormSize(Window window)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        gtkWindow.GetSize(out int w, out int h);
        return new Size(w, h);
    }

    public override void SetFormSize(Window window, Size size)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        gtkWindow.SetDefaultSize(size.Width, size.Height);
    }

    public override SizeF GetPreferredSize(Control control, SizeF availableSpace)
    {
        var widget = control.ToNative();
        if (control is ImageView && control.Size.Width > 1)
        {
            return control.Size;
        }
        return Measure(widget, () =>
        {
            if (widget.IsRealized && widget is not GTK.DrawingArea)
            {
                return base.GetPreferredSize(control, availableSpace);
            }
            widget.GetPreferredSize(out _, out var naturalSize);
            return new SizeF(naturalSize.Width, naturalSize.Height);
        }, clearSizeRequest: widget is not GTK.DrawingArea);
    }

    public override SizeF GetMinimumSize(Control control)
    {
        var widget = control.ToNative();
        return Measure(widget, () =>
        {
            widget.GetPreferredSize(out var minSize, out _);
            return new SizeF(minSize.Width, minSize.Height);
        }, clearSizeRequest: true);
    }

    private static SizeF Measure(GTK.Widget widget, Func<SizeF> measure, bool clearSizeRequest)
    {
        // Overlay children are positioned with margins (see SetFrame), which Gtk includes in size requests, so they
        // need to be cleared while measuring. The size request we set in SetFrame would otherwise act as a minimum.
        // Both are restored afterwards; the overlay then allocates the widget at the same position as before.
        var (marginStart, marginTop) = (widget.MarginStart, widget.MarginTop);
        widget.GetSizeRequest(out var oldWidth, out var oldHeight);
        widget.MarginStart = widget.MarginTop = 0;
        if (clearSizeRequest)
        {
            widget.SetSizeRequest(0, 0);
        }
        try
        {
            return measure();
        }
        finally
        {
            widget.MarginStart = marginStart;
            widget.MarginTop = marginTop;
            if (clearSizeRequest)
            {
                widget.SetSizeRequest(oldWidth, oldHeight);
            }
        }
    }

    public override SizeF GetWrappedSize(Control control, int defaultWidth)
    {
        var widget = control.ToNative();
        if (widget is GTK.Bin { Child: GTK.Label label })
        {
            label.MaxWidthChars = EstimateCharactersWide(defaultWidth, label.GetFont());
            label.GetPreferredSize(out var minSize, out var naturalSize);
            label.GetPreferredHeightForWidth(defaultWidth, out var minHeight, out var naturalHeight);
            return new SizeF(Math.Min(naturalSize.Width + 10, defaultWidth), naturalHeight);
        }
        return base.GetWrappedSize(control, defaultWidth);
    }

    private static int EstimateCharactersWide(int pixelWidth, Pango.FontDescription font)
    {
        // TODO: This could vary based on font and text. Can we do better somehow?
        // Ideally we'd be able to wrap based on a pixel width. Maybe if we put the label in a container?
        var fontSize = font.Size / Pango.Scale.PangoScale;
        var approxCharWidth = fontSize * 0.75;
        return (int) Math.Floor(pixelWidth / approxCharWidth);
    }

    public override void ConfigureEllipsis(Label label)
    {
        var eventBox = (GTK.EventBox) label.ToNative();
        var gtkLabel = (GTK.Label) eventBox.Child;
        gtkLabel.Ellipsize = Pango.EllipsizeMode.End;
    }

    public override void ConfigureDropDown(DropDown dropDown, bool scale)
    {
        if (scale)
        {
            var native = (GTK.ComboBox) ((GTK.EventBox) dropDown.ToNative()).Child;
            var cell = native.Cells.OfType<GTK.CellRendererText>().FirstOrDefault()!;
            // TODO: I should probably test this on more desktop environments
            // Setting the renderer width to 1 allows the width to be set properly as part of layouting
            cell.Width = 1;
            cell.Height = 25;
        }
    }

    public override Size GetClientSize(Window window, bool excludeToolbars)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        gtkWindow.GetSize(out var w, out var h);
        var size = new Size(w, h);
        if (excludeToolbars && window.ToolBar != null)
        {
            var toolbars = window is GtkDesktopForm desktopForm
                ? desktopForm.Toolbars
                : [(GTK.Toolbar) window.ToolBar.ControlObject];
            foreach (var toolbar in toolbars)
            {
                if (toolbar.Orientation == GTK.Orientation.Vertical)
                {
                    // Vertical toolbars are docked on the left or right
                    toolbar.GetPreferredWidth(out _, out int naturalWidth);
                    size -= new Size(naturalWidth, 0);
                }
                else
                {
                    toolbar.GetPreferredHeight(out _, out int naturalHeight);
                    size -= new Size(0, naturalHeight);
                }
            }
        }
        return size;
    }

    public override void SetClientSize(Window window, Size clientSize)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        gtkWindow.Resize(clientSize.Width, clientSize.Height);
    }

    public override void SetMinimumClientSize(Window window, Size minSize)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        gtkWindow.SetSizeRequest(minSize.Width, minSize.Height);
    }

    public override void SetFormLocation(Window window, Point location)
    {
        // TODO: Gtk windows drift if we remember location. For now using the default location is fine.
    }

    public override float GetScaleFactor(Window window)
    {
        // GTK scale factors are integers. Any fractional scaling (e.g. 1.5x) works by rendering at 2x and then scaling
        // down.
        return window.ToNative().ScaleFactor;
    }

    public override void SetImageSize(ImageView imageView, int size)
    {
        // Icons are rendered at the display scale, and the image view draws them to fit its logical size
        imageView.Size = new Size(size, size);
    }

    public override void AttachFrameSizeChanged(Control control, Action<Size> action)
    {
        var widget = control.ToNative();
        void OnNotify(object o, GLib.NotifyArgs args)
        {
            if (widget.WidthRequest > 0 && widget.HeightRequest > 0)
            {
                action(new Size(widget.WidthRequest, widget.HeightRequest));
            }
        }
        widget.AddNotification("width-request", OnNotify);
        widget.AddNotification("height-request", OnNotify);
    }

    public override void AttachDpiDependency(Control control, Action<float> callback)
    {
        if (control.Loaded)
        {
            callback(GetScaleFactor(control.ParentWindow));
        }
        else
        {
            control.Load += (_, _) => callback(GetScaleFactor(control.ParentWindow));
        }
    }

    public override void AttachIconDependency(Control control, Action<float> callback)
    {
        AttachDpiDependency(control, callback);
        // Icons can use the theme's text color
        void OnColorSchemeChanged(object? sender, EventArgs e) =>
            Invoker.Current.Invoke(() => callback(GetScaleFactor(control.ParentWindow)));
        if (control.Loaded)
        {
            ColorScheme.ColorSchemeChanged += OnColorSchemeChanged;
        }
        control.Load += (_, _) => ColorScheme.ColorSchemeChanged += OnColorSchemeChanged;
        control.UnLoad += (_, _) => ColorScheme.ColorSchemeChanged -= OnColorSchemeChanged;
    }

    public override void ConfigureDonateButton(Button button)
    {
        var native = (GTK.Button) button.ToNative();
        native.StyleContext.AddClass("donate-button");
    }

    public override MessageDialogResult ShowMessageDialog(Window? owner, MessageDialogOptions options)
    {
        var dialog = new GTK.MessageDialog((GTK.Window?) (owner ?? DefaultDialogOwner)?.ControlObject,
            GTK.DialogFlags.Modal,
            options.Type switch
            {
                MessageBoxType.Warning => GTK.MessageType.Warning,
                MessageBoxType.Error => GTK.MessageType.Error,
                MessageBoxType.Question => GTK.MessageType.Question,
                _ => GTK.MessageType.Info
            }, GTK.ButtonsType.None, false, "");
        dialog.Text = options.Text;
        dialog.Title = options.Title;
        int GetResponse(MessageDialogResult result) => result switch
        {
            MessageDialogResult.Primary => (int) GTK.ResponseType.Accept,
            MessageDialogResult.Secondary => (int) GTK.ResponseType.Reject,
            _ => (int) GTK.ResponseType.Cancel
        };
        foreach (var (text, result) in options.GetButtons(ButtonOrder))
        {
            var button = (GTK.Button) dialog.AddButton(text.Replace("_", "__"), GetResponse(result));
            if (result == MessageDialogResult.Primary)
            {
                button.StyleContext.AddClass(options.Destructive ? "destructive-action" : "suggested-action");
            }
        }
        dialog.DefaultResponse = (GTK.ResponseType) GetResponse(options.EffectiveDefaultButton);
        var response = (GTK.ResponseType) dialog.Run();
        dialog.Hide();
        dialog.Dispose();
        return response switch
        {
            GTK.ResponseType.Accept => MessageDialogResult.Primary,
            GTK.ResponseType.Reject => MessageDialogResult.Secondary,
            _ => MessageDialogResult.Close
        };
    }

    public override void InitForm(Window window)
    {
        if (window is Dialog dialog)
        {
            dialog.PreLoad += (_, _) => dialog.Owner ??= DefaultDialogOwner;
        }
    }

    public override bool SupportsInlinePreviewToolBar => true;

    public override Control CreateInlinePreviewToolBar(ToolBar toolBar)
    {
        var native = (GTK.Toolbar) toolBar.ControlObject;
        native.IconSize = GTK.IconSize.SmallToolbar;
        native.Style = GTK.ToolbarStyle.Icons;
        native.StyleContext.AddClass("preview-toolbar");
        foreach (var item in native.Children.OfType<GTK.ToolItem>())
        {
            item.Homogeneous = false;
            item.StyleContext.AddClass("preview-toolbar-button");
        }
        native.Mapped += (_, _) =>
        {
            foreach (var item in toolBar.Items)
            {
                if (item.ControlObject is GTK.ToolButton button && item.Image != null)
                {
                    button.IconWidget = item.Image.ToGdk().ToScaledImage(native.ScaleFactor);
                    button.IconWidget.Show();
                }
            }
        };
        return native.AsEto();
    }

    public override void SetDefaultButton(Window window, Button? button)
    {
        base.SetDefaultButton(window, button);
        if (window is not Dialog)
        {
            button?.ToNative().StyleContext.AddClass("suggested-action");
        }
    }

    public override void SetAccessibleName(Control control, string name) =>
        control.ToNative().Accessible.Name = name;

    public override void ConfigureFloatingButton(Button button, string icon)
    {
        var gtkButton = button.ToNative();
        button.Text = "";
        button.Image = IconProvider.GetIcon(icon, IconScenario.FloatingButton, gtkButton.ScaleFactor);
        button.ScaleImage();
        button.Size = Size.Empty;
        gtkButton.StyleContext.AddClass("floating-button");
        gtkButton.SetSizeRequest(0, 0);
    }

    public override void ConfigureJoinedButtons(Button left, Button right)
    {
        left.ToNative().StyleContext.AddClass("joined-left");
        right.ToNative().StyleContext.AddClass("joined-right");
    }

    public override void AttachMouseWheelEvent(Control control, EventHandler<MouseEventArgs> eventHandler)
    {
        var native = control.ToNative();
        // Attach to the child so that the scrollbars don't steal the event from us
        if (native is GTK.EventBox eventBox)
        {
            native = eventBox.Child;
        }
        if (native is GTK.ScrolledWindow scrolledWindow)
        {
            native = scrolledWindow.Child;
        }
        native.ScrollEvent += (sender, args) =>
        {
            var ev = args.Event;
            var newArgs = new MouseEventArgs(
                MouseButtons.None,
                ev.State.ToEtoKey(),
                new PointF((float) ev.X, (float) ev.Y),
                // Negate deltaY to match WinForms
                new SizeF((float) ev.DeltaX, (float) -ev.DeltaY));
            eventHandler.Invoke(sender, newArgs);
            args.RetVal = newArgs.Handled;
        };
    }

    public override void AttachFirstDrawnEvent(Window window, EventHandler<EventArgs> eventHandler)
    {
        var gtkWindow = (GTK.Window) window.ToNative();
        void OnDrawn(object o, GTK.DrawnArgs args)
        {
            gtkWindow.Drawn -= OnDrawn;
            // Drawn is raised before the window's contents are drawn, so wait for the frame to finish
            GLib.Idle.Add(() =>
            {
                eventHandler(window, EventArgs.Empty);
                return false;
            });
        }
        gtkWindow.Drawn += OnDrawn;
    }

    public override void SetSplitterPosition(Splitter splitter, int pos)
    {
        if (splitter.Width == 1)
        {
            // TODO: Fix Eto so that SplitterHandler.EnsurePosition doesn't ignore the specified position
            var paned = (GTK.Paned) splitter.ControlObject;
            void OnDrawn(object o, EventArgs drawnArgs)
            {
                if (splitter.Width != 1)
                {
                    paned.Drawn -= OnDrawn;
                    splitter.Position = pos;
                }
            }
            paned.Drawn += OnDrawn;
        }
        else
        {
            splitter.Position = pos;
        }
    }
}