using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TrashSortingDashboard
{
    // 로그 항목 모델
    public class LogEntry
    {
        public string Icon { get; set; } = "";
        public string Category { get; set; } = "";
        public string Time { get; set; } = "";
        public string Confidence { get; set; } = "";
    }

    // API 응답 모델 - /result
    public class ClassifyResult
    {
        public string category { get; set; } = "";
        public double confidence { get; set; } = 0;
        public double classify_time_ms { get; set; } = 0;
    }

    // API 응답 모델 - /stats
    public class StatsResult
    {
        public int plastic { get; set; } = 0;
        public int can { get; set; } = 0;
        public int general { get; set; } = 0;
        public int total { get; set; } = 0;
        public double avg_confidence { get; set; } = 0;
        public double success_rate { get; set; } = 0;
    }

    // API 응답 모델 - /status
    public class StatusResult
    {
        public string status { get; set; } = "idle";
    }

    public partial class MainWindow : Window
    {
        private HttpClient _httpClient;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _uptimeTimer;
        private DispatcherTimer _cameraTimer;
        private DateTime _startTime;
        private bool _isConnected = false;
        private string _baseUrl = "";
        private string _lastCategory = "";
        private ObservableCollection<LogEntry> _logs;

        public MainWindow()
        {
            InitializeComponent();

            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(3);

            _logs = new ObservableCollection<LogEntry>();
            LogListBox.ItemsSource = _logs;

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _pollTimer.Tick += PollTimer_Tick;

            _cameraTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _cameraTimer.Tick += CameraTimer_Tick;

            _uptimeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _uptimeTimer.Tick += UptimeTimer_Tick;
        }

        // 연결 버튼 클릭
        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isConnected)
            {
                Disconnect();
                return;
            }

            string ip = IpTextBox.Text.Trim();
            string port = PortTextBox.Text.Trim();
            _baseUrl = "http://" + ip + ":" + port;

            try
            {
                ConnectButton.Content = "연결 중...";
                var response = await _httpClient.GetAsync(_baseUrl + "/status");

                if (response.IsSuccessStatusCode)
                {
                    _isConnected = true;
                    _startTime = DateTime.Now;

                    ConnectionDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22C55E"));
                    ConnectionText.Text = "연결됨";
                    ConnectButton.Content = "연결 해제";

                    _pollTimer.Start();
                    _cameraTimer.Start();
                    _uptimeTimer.Start();

                    NoCameraText.Visibility = Visibility.Collapsed;
                    AddLog("시스템 연결 완료", "", "");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("연결 실패!\n\n라즈베리파이 IP와 포트를 확인하세요.\n\n오류: " + ex.Message,
                    "연결 오류", MessageBoxButton.OK, MessageBoxImage.Warning);
                ConnectButton.Content = "연결";
            }
        }

        // 연결 해제
        private void Disconnect()
        {
            _isConnected = false;
            _pollTimer.Stop();
            _cameraTimer.Stop();
            _uptimeTimer.Stop();

            ConnectionDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
            ConnectionText.Text = "연결 끊김";
            ConnectButton.Content = "연결";
            NoCameraText.Visibility = Visibility.Visible;
            CameraImage.Source = null;

            AddLog("시스템 연결 해제", "", "");
        }

        // 데이터 폴링
        private async void PollTimer_Tick(object sender, EventArgs e)
        {
            if (!_isConnected) return;

            try
            {
                await FetchStatus();
                await FetchResult();
                await FetchStats();
            }
            catch (Exception)
            {
                Disconnect();
            }
        }

        // /status API 호출
        private async Task FetchStatus()
        {
            var response = await _httpClient.GetStringAsync(_baseUrl + "/status");
            var status = JsonSerializer.Deserialize<StatusResult>(response);
            if (status == null) return;

            switch (status.status)
            {
                case "idle":
                    StatusEmoji.Text = "⏳";
                    StatusLabel.Text = "대기 중";
                    StatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
                    break;
                case "detecting":
                    StatusEmoji.Text = "🔍";
                    StatusLabel.Text = "인식 중";
                    StatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF"));
                    break;
                case "moving":
                    StatusEmoji.Text = "🦾";
                    StatusLabel.Text = "이동 중";
                    StatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
                    break;
                case "done":
                    StatusEmoji.Text = "✅";
                    StatusLabel.Text = "완료";
                    StatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F0FDF4"));
                    break;
            }
        }

        // /result API 호출
        private async Task FetchResult()
        {
            var response = await _httpClient.GetStringAsync(_baseUrl + "/result");
            var result = JsonSerializer.Deserialize<ClassifyResult>(response);
            if (result == null || string.IsNullOrEmpty(result.category)) return;

            double confidencePercent = result.confidence * 100;

            switch (result.category)
            {
                case "plastic":
                    ResultIcon.Text = "🧴";
                    ResultName.Text = "플라스틱";
                    ResultIconBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF"));
                    break;
                case "can":
                    ResultIcon.Text = "🥫";
                    ResultName.Text = "캔";
                    ResultIconBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
                    break;
                case "general":
                    ResultIcon.Text = "🗑️";
                    ResultName.Text = "일반 쓰레기";
                    ResultIconBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF2F2"));
                    break;
            }

            ConfidenceText.Text = confidencePercent.ToString("F1") + " %";
            ConfidenceBar.Value = confidencePercent;
            ClassifyTimeText.Text = result.classify_time_ms.ToString("F0") + " ms";

            string logKey = result.category + "_" + DateTime.Now.ToString("HHmmss");
            if (logKey != _lastCategory)
            {
                string icon = "";
                string name = "";
                switch (result.category)
                {
                    case "plastic": icon = "🧴"; name = "플라스틱"; break;
                    case "can": icon = "🥫"; name = "캔"; break;
                    case "general": icon = "🗑️"; name = "일반 쓰레기"; break;
                    default: icon = "❓"; name = "알 수 없음"; break;
                }
                AddLog(icon, name, confidencePercent.ToString("F1") + "%");
                _lastCategory = logKey;
            }
        }

        // /stats API 호출
        private async Task FetchStats()
        {
            var response = await _httpClient.GetStringAsync(_baseUrl + "/stats");
            var stats = JsonSerializer.Deserialize<StatsResult>(response);
            if (stats == null) return;

            PlasticCount.Text = stats.plastic.ToString();
            CanCount.Text = stats.can.ToString();
            GeneralCount.Text = stats.general.ToString();
            TotalCountText.Text = stats.total.ToString() + " 개";

            if (stats.total > 0)
            {
                double plasticPct = (double)stats.plastic / stats.total * 100;
                double canPct = (double)stats.can / stats.total * 100;
                double generalPct = (double)stats.general / stats.total * 100;

                PlasticPercent.Text = plasticPct.ToString("F1") + " %";
                CanPercent.Text = canPct.ToString("F1") + " %";
                GeneralPercent.Text = generalPct.ToString("F1") + " %";

                double maxBarWidth = 120;
                PlasticBar.Width = maxBarWidth * plasticPct / 100;
                CanBar.Width = maxBarWidth * canPct / 100;
                GeneralBar.Width = maxBarWidth * generalPct / 100;
            }

            AvgConfidenceText.Text = (stats.avg_confidence * 100).ToString("F1") + " %";
            SuccessRateText.Text = (stats.success_rate * 100).ToString("F1") + " %";
        }

        // 카메라 프레임
        private async void CameraTimer_Tick(object sender, EventArgs e)
        {
            if (!_isConnected) return;

            try
            {
                var imageBytes = await _httpClient.GetByteArrayAsync(_baseUrl + "/camera");
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = new MemoryStream(imageBytes);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                CameraImage.Source = bitmap;
            }
            catch (Exception)
            {
                // 다음 틱에서 재시도
            }
        }

        // 가동 시간
        private void UptimeTimer_Tick(object sender, EventArgs e)
        {
            var elapsed = DateTime.Now - _startTime;
            UptimeText.Text = elapsed.ToString(@"hh\:mm\:ss");
        }

        // 로그 추가
        private void AddLog(string icon, string category, string confidence)
        {
            var entry = new LogEntry
            {
                Icon = icon,
                Category = category,
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Confidence = confidence
            };

            Dispatcher.Invoke(() =>
            {
                _logs.Insert(0, entry);
                if (_logs.Count > 50)
                    _logs.RemoveAt(_logs.Count - 1);
            });
        }

        // 로그 초기화
        private void ClearLog_Click(object sender, RoutedEventArgs e)
        {
            _logs.Clear();
        }

        // 창 닫기
        protected override void OnClosing(CancelEventArgs e)
        {
            if (_pollTimer != null) _pollTimer.Stop();
            if (_cameraTimer != null) _cameraTimer.Stop();
            if (_uptimeTimer != null) _uptimeTimer.Stop();
            if (_httpClient != null) _httpClient.Dispose();
            base.OnClosing(e);
        }
    }
}
