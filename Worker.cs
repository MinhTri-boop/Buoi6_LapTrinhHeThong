using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TradeFileProcessor
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private FileSystemWatcher _watcher;
        
        // Cấu trúc dữ liệu Thread-safe để chống xử lý đúp (Prevent double processing)
        private readonly ConcurrentDictionary<string, bool> _processingFiles = new();

        // Giả sử đường dẫn đã được đọc từ Registry (hard-code tạm để demo)
        private readonly string _inputFolder = @"C:\Trading\Input";
        private readonly string _processedFolder = @"C:\Trading\Processed";

        public Worker(ILogger<Worker> logger)
        {
            _logger = logger;
        }

        public override Task StartAsync(CancellationToken cancellationToken)
        {
            // Đảm bảo thư mục tồn tại trước khi theo dõi
            Directory.CreateDirectory(_inputFolder);
            Directory.CreateDirectory(_processedFolder);
            return base.StartAsync(cancellationToken);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation($"[SYSTEM] Bat dau theo doi thu muc: {_inputFolder}");

            // 1. Cài đặt FileSystemWatcher
            _watcher = new FileSystemWatcher(_inputFolder, "*.json")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true
            };

            // Đăng ký sự kiện khi có file mới
            _watcher.Created += OnFileCreated;

            // Giữ cho Background Service chạy liên tục
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(1000, stoppingToken);
            }
        }

        // Sự kiện này được kích hoạt bởi các luồng (threads) ngầm của hệ điều hành
        private void OnFileCreated(object sender, FileSystemEventArgs e)
        {
            // 2. Xử lý đồng thời (Concurrent Processing)
            // Đẩy việc xử lý sang một Task mới để không làm "tắc nghẽn" FileSystemWatcher
            Task.Run(() => ProcessFileAsync(e.FullPath, e.Name));
        }

        private async Task ProcessFileAsync(string filePath, string fileName)
        {
            // 3. NGĂN CHẶN XỬ LÝ ĐÚP (Prevent Double Processing)
            // TryAdd chỉ trả về True nếu file chưa có trong danh sách. Nếu có rồi, nó sẽ bỏ qua.
            if (!_processingFiles.TryAdd(filePath, true))
            {
                _logger.LogWarning($"[SKIP] File {fileName} dang duoc xu ly boi mot luong khac.");
                return;
            }

            try
            {
                // 4. CHỜ FILE NHẢ KHÓA (Wait for File Unlock)
                if (!WaitForFileUnlock(filePath))
                {
                    _logger.LogError($"[TIMEOUT] Khong the truy cap file {fileName} do OS dang khoa.");
                    return;
                }

                _logger.LogInformation($"[START] Dang xu ly file: {fileName}");

                // Yêu cầu 1: Đọc nội dung file
                string jsonContent = await File.ReadAllTextAsync(filePath);

                // Yêu cầu 2: Giả lập quá trình xử lý (Simulate processing)
                // Dùng await Task.Delay để giải phóng luồng tạm thời (Non-blocking)
                await Task.Delay(2000); 

                // Yêu cầu 3: Di chuyển sang thư mục Processed
                string destPath = Path.Combine(_processedFolder, fileName);
                
                // Tránh lỗi nếu file đích đã tồn tại bằng cách thêm Guid
                if (File.Exists(destPath)) 
                    destPath = Path.Combine(_processedFolder, $"{Guid.NewGuid():N}_{fileName}");

                File.Move(filePath, destPath);

                _logger.LogInformation($"[DONE] Da xu ly va di chuyen thanh cong: {fileName}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[ERROR] Loi khi xu ly file {fileName}: {ex.Message}");
            }
            finally
            {
                // Xong việc (hoặc lỗi) thì gỡ file khỏi danh sách để giải phóng bộ nhớ
                _processingFiles.TryRemove(filePath, out _);
            }
        }

        // Hàm hỗ trợ: Liên tục thử mở file cho đến khi Hệ điều hành copy xong
        private bool WaitForFileUnlock(string filePath)
        {
            for (int i = 0; i < 10; i++) // Thử tối đa 10 lần (5 giây)
            {
                try
                {
                    using (FileStream fs = File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        return true; // Mở thành công -> File đã sẵn sàng
                    }
                }
                catch (IOException)
                {
                    Thread.Sleep(500); // Ngủ 0.5s rồi thử lại
                }
            }
            return false;
        }

        public override Task StopAsync(CancellationToken cancellationToken)
        {
            _watcher?.Dispose();
            _logger.LogInformation("[SYSTEM] Service da dung.");
            return base.StopAsync(cancellationToken);
        }
    }
}