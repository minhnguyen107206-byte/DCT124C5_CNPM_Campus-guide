using CampusGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusGuide.Web.Areas.Admin.Controllers;

/// <summary>Xuất / chuyển file audio từ Folder 1 sang Folder 2.</summary>
public class AudioExportController : AdminControllerBase
{
    private readonly AudioExportService _svc;
    public AudioExportController(AudioExportService svc) => _svc = svc;

    public async Task<IActionResult> Index(string src = "audio_folder1", string dst = "audio_folder2")
    {
        src = AudioExportService.SanitizeFolder(src, "audio_folder1");
        dst = AudioExportService.SanitizeFolder(dst, "audio_folder2");

        // Nếu Folder 1 còn trống lần đầu thì tạo sẵn 5 file audio mẫu để demo ngay
        if (_svc.ListAudioFiles(src).Count == 0 && src == "audio_folder1")
            await _svc.SeedSampleAudiosAsync(src, 5);

        ViewBag.Src = src;
        ViewBag.Dst = dst;
        ViewBag.SrcPath = _svc.GetFolderPath(src);
        ViewBag.DstPath = _svc.GetFolderPath(dst);
        ViewBag.SrcFiles = _svc.ListAudioFiles(src);
        ViewBag.DstFiles = _svc.ListAudioFiles(dst);
        return View();
    }

    [HttpPost]
    public IActionResult Transfer(string src, string dst, bool moveMode = false, string[]? files = null)
    {
        try
        {
            var res = _svc.Transfer(src, dst, moveMode, files);
            var verb = res.MoveMode ? "di chuyển" : "sao chép (xuất)";
            if (res.CopiedCount == 0)
                Fail($"Không có file audio nào trong {res.SourceFolder} để {verb}.");
            else
                Success($"Đã {verb} thành công {res.CopiedCount} file audio từ [{res.SourceFolder}] → [{res.TargetFolder}].");
            return RedirectToAction(nameof(Index), new { src = res.SourceFolder, dst = res.TargetFolder });
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
            return RedirectToAction(nameof(Index), new { src, dst });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Seed(string src = "audio_folder1", string dst = "audio_folder2")
    {
        var n = await _svc.SeedSampleAudiosAsync(src, 5);
        Success(n > 0 ? $"Đã tạo thêm {n} file audio mẫu vào [{src}]." : $"Thư mục [{src}] đã có đủ file audio mẫu.");
        return RedirectToAction(nameof(Index), new { src, dst });
    }

    [HttpPost]
    public async Task<IActionResult> Upload(string src, string dst, IFormFile? audioFile)
    {
        if (audioFile == null || audioFile.Length == 0)
        {
            Fail("Vui lòng chọn một file audio để tải vào Folder 1.");
            return RedirectToAction(nameof(Index), new { src, dst });
        }
        try
        {
            await _svc.SaveUploadedAsync(src, audioFile);
            Success($"Đã tải file '{audioFile.FileName}' vào [{src}].");
        }
        catch (Exception ex) { Fail(ex.Message); }
        return RedirectToAction(nameof(Index), new { src, dst });
    }

    [HttpPost]
    public IActionResult ClearTarget(string src, string dst)
    {
        var n = _svc.ClearFolder(dst);
        Success($"Đã xoá {n} file audio trong [{dst}].");
        return RedirectToAction(nameof(Index), new { src, dst });
    }

    [HttpGet]
    public IActionResult DownloadZip(string dst = "audio_folder2")
    {
        var safe = AudioExportService.SanitizeFolder(dst, "audio_folder2");
        var bytes = _svc.ZipFolder(safe);
        return File(bytes, "application/zip", $"{safe}.zip");
    }
}
