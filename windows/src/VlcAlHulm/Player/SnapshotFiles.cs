using System.Text.RegularExpressions;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace VlcAlHulm.Player;

/// <summary>
/// Plan 1 note 6: where a snapshot goes, what it is called, its format and the clipboard
/// (Settings › Video › Snapshots). The frame itself comes from PlayerEngine.TakeSnapshot as a PNG.
/// </summary>
internal static class SnapshotFiles
{
    /// <summary>Used while "Save to" is empty.</summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "VLC الحلم");

    /// <summary>"png", "jpg" or "tiff" for the Format row's PNG, JPG and TIFF.</summary>
    public static string Extension(string format) => format switch { "JPG" => "jpg", "TIFF" => "tiff", _ => "png" };

    /// <summary>The prefix with the characters a file name cannot hold replaced.</summary>
    public static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var safe = new string([.. name.Select(c => bad.Contains(c) ? '_' : c)]).Trim().TrimEnd('.');
        return safe.Length == 0 ? "Snapshot" : safe;
    }

    /// <summary>
    /// "prefix 0001.png", one past the highest number already in the folder for that prefix (in any format);
    /// without numbering "prefix 2026-12-06 10.30.05.png", with " (2)" when that name is taken.
    /// </summary>
    public static string NextPath(string folder, string prefix, string extension, bool sequential)
    {
        if (sequential)
        {
            var numbered = new Regex("^" + Regex.Escape(prefix) + @" (\d{4,9})\.[A-Za-z]+$", RegexOptions.CultureInvariant);
            var last = Directory.EnumerateFiles(folder)
                .Select(file => numbered.Match(Path.GetFileName(file)))
                .Where(match => match.Success)
                .Select(match => long.Parse(match.Groups[1].Value))
                .DefaultIfEmpty(0)
                .Max();
            return Path.Combine(folder, $"{prefix} {last + 1:0000}.{extension}");
        }
        var stem = $"{prefix} {DateTime.Now:yyyy-MM-dd HH.mm.ss}";
        var path = Path.Combine(folder, $"{stem}.{extension}");
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{stem} ({i}).{extension}");
        return path;
    }

    /// <summary>
    /// Moves libvlc's PNG to <paramref name="path"/>, re-encoded for its extension and turned like the picture
    /// on screen: note 8's flip and rotation are a transform on the video surface, which the snapshot does not see.
    /// </summary>
    public static async Task SaveAsync(string png, string path, BitmapFlip flip, BitmapRotation rotation)
    {
        var extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if (extension == "png" && flip == BitmapFlip.None && rotation == BitmapRotation.None)
        {
            File.Move(png, path);
            return;
        }
        SoftwareBitmap bitmap;
        using (var input = File.OpenRead(png).AsRandomAccessStream())
        {
            var decoder = await BitmapDecoder.CreateAsync(input);
            bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                new BitmapTransform { Flip = flip, Rotation = rotation },
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        }
        using (bitmap)
        {
            var encoderId = extension switch
            {
                "jpg" => BitmapEncoder.JpegEncoderId,
                "tiff" => BitmapEncoder.TiffEncoderId,
                _ => BitmapEncoder.PngEncoderId,
            };
            try
            {
                using var output = File.Create(path).AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(encoderId, output);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync();
            }
            catch
            {
                File.Delete(path); // no half-written picture left behind
                throw;
            }
        }
        File.Delete(png);
    }

    /// <summary>
    /// The picture on the clipboard, as an image and as the file, kept after the app closes. Another app can
    /// hold the clipboard for a moment, so it tries a few times; false when it stayed busy.
    /// </summary>
    public static async Task<bool> CopyAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
                package.SetBitmap(RandomAccessStreamReference.CreateFromFile(file));
                package.SetStorageItems([file]);
                Clipboard.SetContent(package);
                Clipboard.Flush();
                return true;
            }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 4)
            {
                await Task.Delay(150);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                return false;
            }
        }
    }
}
