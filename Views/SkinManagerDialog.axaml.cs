using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using NodePulse.Helpers;
using NodePulse.Models;
using NodePulse.Services;

namespace NodePulse.Views;

public partial class SkinItem : ObservableObject
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public bool IsBuiltIn { get; set; }

    [ObservableProperty] private Bitmap? _preview;
}

public partial class SkinManagerDialog : Window
{
    public string? SelectedSkinPath { get; private set; }

    private readonly Account _account;

    public SkinManagerDialog()
    {
        InitializeComponent();
        _account = new Account();
        Loaded += (_, _) => _ = LoadAllAsync();
    }

    public SkinManagerDialog(Account account) : this()
    {
        _accountOverride = account;
    }

    private Account? _accountOverride;

    private Account EffectiveAccount => _accountOverride ?? _account;

    private async Task LoadAllAsync()
    {
        var builtIn = new ObservableCollection<SkinItem>();
        foreach (var name in BuiltInSkinService.Names)
        {
            builtIn.Add(new SkinItem
            {
                Name = BuiltInSkinService.DisplayName(name),
                Path = BuiltInSkinService.ToPath(name),
                IsBuiltIn = true
            });
        }

        var imported = new List<SkinItem>();

        var skinsDir = Path.Combine(PathHelper.DataDirectory, "skins");
        if (Directory.Exists(skinsDir))
        {
            foreach (var file in Directory.GetFiles(skinsDir, "*.png")
                                           .OrderByDescending(File.GetLastWriteTime))
            {
                imported.Add(new SkinItem
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Path = file,
                    IsBuiltIn = false
                });
            }
        }

        BuiltInList.ItemsSource = builtIn;
        ImportedList.ItemsSource = imported;

        EmptyHint.IsVisible = imported.Count == 0;

        var currentPath = EffectiveAccount.LocalSkinPath ?? "";
        string statusText;
        if (string.IsNullOrEmpty(currentPath))
            statusText = "当前使用：史蒂夫 Steve";
        else if (currentPath == "__alex__")
            statusText = "当前使用：艾利克斯 Alex";
        else if (BuiltInSkinService.TryGetName(currentPath, out var builtinName))
            statusText = $"当前使用：{BuiltInSkinService.DisplayName(builtinName)}";
        else
            statusText = $"当前使用：{Path.GetFileNameWithoutExtension(currentPath)}";
        StatusLabel.Text = statusText;

        foreach (var item in builtIn) _ = LoadPreviewAsync(item);
        foreach (var item in imported) _ = LoadPreviewAsync(item);
    }

    private static async Task LoadPreviewAsync(SkinItem item)
    {
        try
        {
            byte[]? bytes = null;

            if (item.IsBuiltIn)
            {
                var name = BuiltInSkinService.TryGetName(item.Path, out var n) ? n : "Steve";
                bytes = BuiltInSkinService.ReadBytes(name);
            }
            else if (File.Exists(item.Path))
            {
                bytes = await File.ReadAllBytesAsync(item.Path);
            }

            if (bytes == null || bytes.Length < 100) return;

            var bmp = CropHeadFromSkin(bytes);
            if (bmp != null)
                item.Preview = bmp;
        }
        catch { }
    }

    private static Bitmap? CropHeadFromSkin(byte[] skinBytes)
    {
        try
        {
            using var ms = new MemoryStream(skinBytes);
            using var src = new Bitmap(ms);

            int w = src.PixelSize.Width;
            int h = src.PixelSize.Height;
            if (w != h || w < 64) return null;

            int scale = w / 64;
            if (scale < 1) scale = 1;

            const int outSize = 128;
            var output = new RenderTargetBitmap(new PixelSize(outSize, outSize));

            using (var ctx = output.CreateDrawingContext(false))
            {
                var srcRect = new Rect(8 * scale, 8 * scale, 8 * scale, 8 * scale);
                var dstRect = new Rect(0, 0, outSize, outSize);

                using (ctx.PushRenderOptions(new RenderOptions
                {
                    BitmapInterpolationMode = BitmapInterpolationMode.None
                }))
                {
                    ctx.DrawImage(src, srcRect, dstRect);
                }
            }

            return output;
        }
        catch
        {
            return null;
        }
    }

    private void OnSkinClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        if (btn.Tag is not SkinItem item) return;

        SelectedSkinPath = item.Path;
        Close();
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        SelectedSkinPath = null;
        Close();
    }
}