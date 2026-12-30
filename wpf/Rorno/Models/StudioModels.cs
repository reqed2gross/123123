using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Rorno.Models
{
    public enum MediaColorLabel
    {
        None = 0,
        Red = 1,
        Amber = 2,
        Emerald = 3,
        Sky = 4,
        Violet = 5
    }

    public enum NotificationKind
    {
        Download = 0,
        System = 1,
        Error = 2
    }

    public class AppNotification : INotifyPropertyChanged
    {
        private bool _isRead;

        public string Id { get; set; }
        public NotificationKind Kind { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public string Timestamp { get; set; }

        public bool IsRead
        {
            get { return _isRead; }
            set
            {
                if (_isRead == value)
                {
                    return;
                }
                _isRead = value;
                RaisePropertyChanged(nameof(IsRead));
            }
        }

        public AppNotification()
        {
            Id = Guid.NewGuid().ToString("N");
            Kind = NotificationKind.System;
            Title = string.Empty;
            Message = string.Empty;
            Timestamp = DateTime.Now.ToString("HH:mm");
        }

        public AppNotification(NotificationKind kind, string title, string message)
        {
            Id = Guid.NewGuid().ToString("N");
            Kind = kind;
            Title = title ?? string.Empty;
            Message = message ?? string.Empty;
            Timestamp = DateTime.Now.ToString("HH:mm");
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }

    public class DownloadHistoryEntry
    {
        public string Id { get; set; }
        public long PostId { get; set; }
        public string Title { get; set; }
        public double FileSizeMb { get; set; }
        public string LocalPath { get; set; }
        public string Timestamp { get; set; }
        public string Status { get; set; }

        public DownloadHistoryEntry()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = string.Empty;
            LocalPath = string.Empty;
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            Status = "completed";
        }
    }

    public class LayoutPreset
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsBuiltIn { get; set; }
        public AppTheme Theme { get; set; }
        public HomeViewMode ViewMode { get; set; }
        public double CornerRadius { get; set; }
        public int AdaptiveCardMinWidth { get; set; }
        public bool BlurEnabled { get; set; }
        public AnimationSpeed AnimationSpeed { get; set; }
        public bool PerformanceMode { get; set; }

        public LayoutPreset()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = string.Empty;
            Description = string.Empty;
            Theme = AppTheme.Oled;
            ViewMode = HomeViewMode.Grid;
            CornerRadius = 10.0;
            AdaptiveCardMinWidth = 260;
            BlurEnabled = true;
            AnimationSpeed = AnimationSpeed.Smooth;
            PerformanceMode = false;
        }
    }

    public class PinnedSearchItem
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Query { get; set; }
        public string CoverPath { get; set; }

        public PinnedSearchItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Label = string.Empty;
            Query = string.Empty;
            CoverPath = string.Empty;
        }

        public PinnedSearchItem(string label, string query, string coverPath = "")
        {
            Id = Guid.NewGuid().ToString("N");
            Label = label ?? string.Empty;
            Query = query ?? string.Empty;
            CoverPath = coverPath ?? string.Empty;
        }
    }

    public class PostViewInfo
    {
        public long PostId { get; set; }
        public string ViewedAt { get; set; }
        public int ViewCount { get; set; }
        public double WatchSeconds { get; set; }
    }

    public class WatchProgressInfo
    {
        public long PostId { get; set; }
        public double PositionSeconds { get; set; }
        public double DurationSeconds { get; set; }
        public string UpdatedAt { get; set; }
    }

    public class TagAliasItem
    {
        public string Alias { get; set; }
        public string Canonical { get; set; }

        public TagAliasItem()
        {
            Alias = string.Empty;
            Canonical = string.Empty;
        }

        public TagAliasItem(string alias, string canonical)
        {
            Alias = alias ?? string.Empty;
            Canonical = canonical ?? string.Empty;
        }

        public string DisplayText
        {
            get { return Alias + " → " + Canonical; }
        }
    }

    public class SmartCollectionBlock
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string QueryTag { get; set; }
        public int Count { get; set; }

        public SmartCollectionBlock(string id, string title, string subtitle, string queryTag, int count)
        {
            Id = id ?? string.Empty;
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            QueryTag = queryTag ?? string.Empty;
            Count = count;
        }
    }

    public class StatBarItem
    {
        public string Label { get; set; }
        public int Count { get; set; }
        public double BarWidthPx { get; set; }
        public string PercentText { get; set; }

        public StatBarItem(string label, int count, double barWidthPx, string percentText)
        {
            Label = label ?? string.Empty;
            Count = count;
            BarWidthPx = Math.Max(4.0, barWidthPx);
            PercentText = percentText ?? string.Empty;
        }
    }

    public class CollectionStatsModel
    {
        public int TotalPosts { get; set; }
        public int PhotoCount { get; set; }
        public int VideoCount { get; set; }
        public double PhotoBarWidthPx { get; set; }
        public double VideoBarWidthPx { get; set; }
        public double AverageRating { get; set; }
        public long TotalSizeBytes { get; set; }
        public string TotalSizeText { get; set; }
        public string AverageRatingText { get; set; }
        public System.Collections.Generic.List<StatBarItem> TopTags { get; set; }
        public System.Collections.Generic.List<StatBarItem> TopAuthors { get; set; }

        public CollectionStatsModel()
        {
            TotalSizeText = "0 МБ";
            AverageRatingText = "—";
            TopTags = new System.Collections.Generic.List<StatBarItem>();
            TopAuthors = new System.Collections.Generic.List<StatBarItem>();
        }
    }
}

