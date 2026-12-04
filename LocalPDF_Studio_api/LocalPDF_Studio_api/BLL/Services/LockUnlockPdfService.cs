/**
 * LocalPDF Studio - Offline PDF Toolkit
 * ======================================
 * 
 * @author      Md. Alinur Hossain <alinur1160@gmail.com>
 * @license     AGPL 3.0 (GNU Affero General Public License version 3)
 * @website     https://alinur1.github.io/LocalPDF_Studio_Website/
 * @repository  https://github.com/Alinur1/LocalPDF_Studio
 * 
 * Copyright (c) 2025 Md. Alinur Hossain. All rights reserved.
 * 
 * Architecture:
 * - Frontend: Electron + HTML/CSS/JS
 * - Backend: ASP.NET Core Web API, Python
 * - PDF Engine: PdfSharp + Mozilla PDF.js
**/


using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using LocalPDF_Studio_api.BLL.Interfaces;
using LocalPDF_Studio_api.DAL.Models.LockUnlockPdfModel;

namespace LocalPDF_Studio_api.BLL.Services
{
    public class LockUnlockPdfService : ILockUnlockPdfInterface
    {
        private readonly ILogger<LockUnlockPdfService> _logger;
        private readonly IPdfRepairInterface _pdfRepairService;

        public LockUnlockPdfService(ILogger<LockUnlockPdfService> logger, IPdfRepairInterface pdfRepairService)
        {
            _logger = logger;
            _pdfRepairService = pdfRepairService;
        }

        public async Task<byte[]> ProcessPdfAsync(LockUnlockRequest request)
        {
            return await Task.Run(() => ProcessPdfSync(request));
        }

        private byte[] ProcessPdfSync(LockUnlockRequest request)
        {
            try
            {
                if (!File.Exists(request.FilePath))
                    throw new FileNotFoundException($"File not found: {request.FilePath}");

                _logger.LogInformation("Processing PDF {Operation}: {FilePath}", request.Operation, request.FilePath);

                return request.Operation.ToLower() switch
                {
                    "lock" => LockPdf(request),
                    "unlock" => UnlockPdf(request),
                    _ => throw new ArgumentException($"Invalid operation: {request.Operation}")
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing PDF {Operation}: {FilePath}", request.Operation, request.FilePath);
                throw;
            }
        }

        private byte[] LockPdf(LockUnlockRequest request)
        {
            if (request.LockOptions == null)
                throw new ArgumentNullException(nameof(request.LockOptions), "Lock options are required for locking operation");

            var lockOptions = request.LockOptions;

            if (string.IsNullOrWhiteSpace(lockOptions.OpenPassword))
                throw new ArgumentException("Open password is required for locking PDF");

            if (lockOptions.OpenPassword.Length < 3)
                throw new ArgumentException("Open password must be at least 3 characters long");

            string? repairedPath = null;
            try
            {
                var document = OpenPdfForModification(request.FilePath, out repairedPath);
                try
                {
                    document.SecuritySettings.UserPassword = lockOptions.OpenPassword;
                    document.SecuritySettings.OwnerPassword = lockOptions.OpenPassword;

                    switch (lockOptions.EncryptionLevel)
                    {
                        case 40:
                            Console.WriteLine("Applying encryption level: 40-bit");
                            document.SecurityHandler.SetEncryptionToV1();  // 40-bit RC4
                            break;
                        case 128:
                            Console.WriteLine("Applying encryption level: 128-bit");
                            document.SecurityHandler.SetEncryptionToV4UsingAES();  // 128-bit AES
                            break;
                        case 256:
                            Console.WriteLine("Applying encryption level: 256-bit");
                            document.SecurityHandler.SetEncryptionToV5();  // 256-bit AES
                            break;
                        default:
                            Console.WriteLine("Applying default encryption level: Default = 128-bit");
                            document.SecurityHandler.SetEncryptionToV4UsingAES();  // fallback to 128-bit
                            break;
                    }

                    using var memoryStream = new MemoryStream();
                    document.Save(memoryStream, false);

                    _logger.LogInformation("PDF locked successfully with {EncryptionLevel}-bit encryption: {FilePath}",
                        lockOptions.EncryptionLevel, request.FilePath);
                    return memoryStream.ToArray();
                }
                finally
                {
                    document.Close();
                }
            }
            finally
            {
                DeleteFileIfExists(repairedPath);
            }
        }

        private byte[] UnlockPdf(LockUnlockRequest request)
        {
            if (request.UnlockOptions == null)
                throw new ArgumentNullException(nameof(request.UnlockOptions), "Unlock options are required for unlocking operation");

            var unlockOptions = request.UnlockOptions;

            if (string.IsNullOrWhiteSpace(unlockOptions.Password))
                throw new ArgumentException("Password is required for unlocking PDF");

            string? repairedPath = null;
            try
            {
                _logger.LogInformation("Unlocking PDF with password length: {PasswordLength}", unlockOptions.Password.Length);

                var sourceDoc = OpenPdfForImport(request.FilePath, unlockOptions.Password, out repairedPath);
                try
                {
                    var newDoc = new PdfDocument();
                    try
                    {
                        foreach (PdfPage page in sourceDoc.Pages)
                        {
                            newDoc.AddPage(page);
                        }

                        using var memoryStream = new MemoryStream();
                        newDoc.Save(memoryStream, false);

                        _logger.LogInformation("PDF unlocked successfully. Original size: {OriginalSize}, Unlocked size: {UnlockedSize}",
                            new FileInfo(request.FilePath).Length, memoryStream.Length);

                        return memoryStream.ToArray();
                    }
                    finally
                    {
                        newDoc.Close();
                    }
                }
                finally
                {
                    sourceDoc.Close();
                }
            }
            catch (PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Wrong password provided for PDF: {FilePath}", request.FilePath);
                throw new UnauthorizedAccessException("Incorrect password. Please check the password and try again.");
            }
            catch (ArgumentException)
            {
                // Automatic repair failed. Keep the friendly error thrown by the repair path.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error unlocking PDF: {FilePath}", request.FilePath);
                throw new InvalidOperationException($"Failed to unlock PDF: {ex.Message}");
            }
            finally
            {
                DeleteFileIfExists(repairedPath);
            }
        }

        private PdfDocument OpenPdfForModification(string filePath, out string? repairedPath)
        {
            repairedPath = null;

            try
            {
                return PdfReader.Open(filePath, PdfDocumentOpenMode.Modify);
            }
            catch (Exception ex) when (IsMalformedPdfException(ex))
            {
                _logger.LogWarning(ex, "PdfSharp could not parse the PDF. Attempting automatic repair: {FilePath}", filePath);
                repairedPath = RepairPdf(filePath, null);
                return OpenRepairedPdf(repairedPath, PdfDocumentOpenMode.Modify);
            }
        }

        private PdfDocument OpenPdfForImport(string filePath, string password, out string? repairedPath)
        {
            repairedPath = null;

            try
            {
                return PdfReader.Open(filePath, password, PdfDocumentOpenMode.Import);
            }
            catch (Exception ex) when (IsMalformedPdfException(ex))
            {
                _logger.LogWarning(ex, "PdfSharp could not parse the PDF. Attempting automatic repair: {FilePath}", filePath);
                repairedPath = RepairPdf(filePath, password);
                return OpenRepairedPdf(repairedPath, PdfDocumentOpenMode.Import, password);
            }
        }

        private string RepairPdf(string filePath, string? password)
        {
            try
            {
                var repairedPath = _pdfRepairService.Repair(filePath, password);
                _logger.LogInformation("PDF repaired successfully before locking/unlocking: {FilePath}", filePath);
                return repairedPath;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Automatic PDF repair failed: {FilePath}", filePath);
                throw new ArgumentException("This PDF has a damaged internal structure and could not be repaired automatically.", ex);
            }
        }

        private PdfDocument OpenRepairedPdf(string repairedPath, PdfDocumentOpenMode openMode, string? password = null)
        {
            try
            {
                return password == null
                    ? PdfReader.Open(repairedPath, openMode)
                    : PdfReader.Open(repairedPath, password, openMode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PdfSharp could not open the repaired PDF: {RepairedPath}", repairedPath);
                throw new ArgumentException("This PDF has a damaged internal structure and could not be repaired automatically.", ex);
            }
        }

        private static bool IsMalformedPdfException(Exception ex)
        {
            if (ex is ArgumentOutOfRangeException)
                return true;

            if (ex is PdfReaderException readerException)
            {
                // Password errors are handled separately and must never trigger repair.
                return !readerException.Message.Contains("password", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private static void DeleteFileIfExists(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            try { File.Delete(path); } catch { /* Cleanup best effort */ }
        }
    }
}
