using System.Text.Json;
using System.Drawing;
using System.Globalization;

namespace TaskTimeTracker;

internal sealed class WorkEntry
{
    public string Task { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public double DurationSeconds { get; set; }
    public double Seconds => DurationSeconds > 0 ? DurationSeconds : Math.Max(0, (End - Start).TotalSeconds);
}
internal sealed class ActiveWork
{
    public string Task { get; set; } = "";
    public DateTime FirstStart { get; set; }
    public DateTime? SegmentStart { get; set; }
    public double CompletedSeconds { get; set; }
}
internal sealed class StoreData
{
    public List<WorkEntry> Entries { get; set; } = new();
    public ActiveWork? Active { get; set; }
}

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    readonly string dataPath = Path.Combine(AppContext.BaseDirectory, "work-log.json");
    StoreData data = new();
    readonly ComboBox taskBox = new();
    readonly Button startButton = new();
    readonly Button pauseButton = new();
    readonly Button finishButton = new();
    readonly Label timerLabel = new();
    readonly Label todayLabel = new();
    readonly Label statusLabel = new();
    readonly DateTimePicker dayPicker = new();
    readonly DataGridView grid = new();
    readonly DataGridView taskTotalsGrid = new();
    readonly System.Windows.Forms.Timer clock = new() { Interval = 500 };

    static readonly Color Ink = Color.FromArgb(31, 41, 55);
    static readonly Color Muted = Color.FromArgb(107, 114, 128);
    static readonly Color Blue = Color.FromArgb(37, 99, 235);
    static readonly Color Green = Color.FromArgb(22, 163, 74);
    static readonly Color Border = Color.FromArgb(229, 231, 235);

    public MainForm()
    {
        Text = "作業時間トラッカー";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? System.Drawing.SystemIcons.Application;
        MinimumSize = new Size(1000, 760);
        Size = new Size(1100, 820);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(248, 250, 252);
        Font = new Font("Yu Gothic UI", 10F);
        BuildUi();
        LoadData();
        RefreshAll();
        clock.Tick += (_, _) => RefreshClock();
        clock.Start();
        FormClosing += (_, _) => SaveData();
    }

    void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(28, 22, 28, 22) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 310));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill };
        var title = new Label { Text = "作業時間トラッカー", Font = new Font("Yu Gothic UI", 21, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(0, 0) };
        var subtitle = new Label { Text = "タスクごとの時間を記録して、毎日の作業を見える化", Font = new Font("Yu Gothic UI", 10), ForeColor = Muted, AutoSize = true, Location = new Point(2, 39) };
        header.Controls.Add(title); header.Controls.Add(subtitle); root.Controls.Add(header, 0, 0);

        var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(22) };
        card.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, Border, ButtonBorderStyle.Solid);
        root.Controls.Add(card, 0, 1);
        var taskCaption = new Label { Text = "作業するタスク", ForeColor = Ink, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Location = new Point(24, 20) };
        card.Controls.Add(taskCaption);
        taskBox.Location = new Point(24, 49); taskBox.Size = new Size(440, 36); taskBox.Font = new Font(Font.FontFamily, 11); taskBox.DropDownStyle = ComboBoxStyle.DropDown; taskBox.AutoCompleteMode = AutoCompleteMode.SuggestAppend; taskBox.AutoCompleteSource = AutoCompleteSource.ListItems;
        card.Controls.Add(taskBox);
        timerLabel.Text = "00:00:00"; timerLabel.Font = new Font("Yu Gothic UI", 42, FontStyle.Bold); timerLabel.ForeColor = Ink; timerLabel.AutoSize = true; timerLabel.Location = new Point(22, 100); card.Controls.Add(timerLabel);
        statusLabel.Text = "タスクを入力または選択してください"; statusLabel.Font = new Font(Font.FontFamily, 9); statusLabel.ForeColor = Muted; statusLabel.AutoSize = true; statusLabel.Location = new Point(28, 178); card.Controls.Add(statusLabel);
        startButton.Text = "▶  開始"; startButton.Size = new Size(142, 44); startButton.Location = new Point(24, 218); StyleButton(startButton, Blue); startButton.Click += (_, _) => StartWork(); card.Controls.Add(startButton);
        pauseButton.Text = "⏸  中断"; pauseButton.Size = new Size(142, 44); pauseButton.Location = new Point(178, 218); StyleButton(pauseButton, Color.FromArgb(75, 85, 99)); pauseButton.Click += (_, _) => PauseWork(); card.Controls.Add(pauseButton);
        finishButton.Text = "■  終了"; finishButton.Size = new Size(142, 44); finishButton.Location = new Point(332, 218); StyleButton(finishButton, Green); finishButton.Click += (_, _) => FinishWork(); card.Controls.Add(finishButton);

        var summary = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.FromArgb(239, 246, 255), Padding = new Padding(12) };
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36)); summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        root.Controls.Add(summary, 0, 2);
        var dayTotalPanel = new Panel { Dock = DockStyle.Fill };
        var sumTitle = new Label { Text = "選択日の合計作業時間", Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 175), AutoSize = true, Location = new Point(6, 8) }; dayTotalPanel.Controls.Add(sumTitle);
        todayLabel.Text = "0時間 00分"; todayLabel.Font = new Font("Yu Gothic UI", 23, FontStyle.Bold); todayLabel.ForeColor = Color.FromArgb(29, 78, 216); todayLabel.AutoSize = true; todayLabel.Location = new Point(4, 34); dayTotalPanel.Controls.Add(todayLabel);
        summary.Controls.Add(dayTotalPanel, 0, 0);
        var taskTotalsPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(10, 0, 0, 0) };
        taskTotalsPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 25)); taskTotalsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var taskTotalsTitle = new Label { Text = "タスク別の作業時間", Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 175), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        taskTotalsPanel.Controls.Add(taskTotalsTitle, 0, 0);
        ConfigureGrid(taskTotalsGrid);
        taskTotalsGrid.Columns.Add("Task", "タスク"); taskTotalsGrid.Columns.Add("Duration", "合計時間"); taskTotalsGrid.Columns[0].FillWeight = 70; taskTotalsGrid.Columns[1].FillWeight = 30;
        taskTotalsGrid.RowTemplate.Height = 25;
        taskTotalsPanel.Controls.Add(taskTotalsGrid, 0, 1);
        summary.Controls.Add(taskTotalsPanel, 1, 0);

        var historyWrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(0, 12, 0, 0) };
        historyWrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 44)); historyWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.Controls.Add(historyWrap, 0, 3);
        var historyHeader = new Panel { Dock = DockStyle.Fill };
        var historyTitle = new Label { Text = "作業履歴", Font = new Font(Font, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(0, 8) }; historyHeader.Controls.Add(historyTitle);
        var deleteButton = new Button { Text = "選択行を削除", Dock = DockStyle.Fill, Margin = new Padding(8, 2, 0, 0) };
        StyleButton(deleteButton, Color.FromArgb(185, 28, 28)); deleteButton.Font = new Font(Font.FontFamily, 9, FontStyle.Bold); deleteButton.Click += (_, _) => DeleteSelectedEntry();
        dayPicker.Format = DateTimePickerFormat.Custom; dayPicker.CustomFormat = "yyyy年 M月 d日"; dayPicker.Dock = DockStyle.Fill; dayPicker.Margin = new Padding(0, 2, 0, 0); dayPicker.ValueChanged += (_, _) => { RefreshHistory(); RefreshClock(); };
        var historyActions = new TableLayoutPanel { Dock = DockStyle.Right, Width = 310, Height = 34, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        historyActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178)); historyActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
        historyActions.Controls.Add(dayPicker, 0, 0); historyActions.Controls.Add(deleteButton, 1, 0); historyHeader.Controls.Add(historyActions);
        historyWrap.Controls.Add(historyHeader, 0, 0);
        ConfigureGrid(grid); grid.RowTemplate.Height = 34;
        grid.Columns.Add("Task", "タスク"); grid.Columns.Add("Start", "開始"); grid.Columns.Add("End", "終了"); grid.Columns.Add("Duration", "作業時間"); grid.Columns[0].FillWeight = 42; grid.Columns[1].FillWeight = 18; grid.Columns[2].FillWeight = 18; grid.Columns[3].FillWeight = 22;
        historyWrap.Controls.Add(grid, 0, 1);
    }

    void ConfigureGrid(DataGridView view)
    {
        view.Dock = DockStyle.Fill; view.ReadOnly = true; view.AllowUserToAddRows = false; view.AllowUserToDeleteRows = false; view.RowHeadersVisible = false; view.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill; view.BackgroundColor = Color.White; view.BorderStyle = BorderStyle.FixedSingle; view.GridColor = Border; view.SelectionMode = DataGridViewSelectionMode.FullRowSelect; view.MultiSelect = false; view.EnableHeadersVisualStyles = false; view.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(243, 244, 246); view.ColumnHeadersDefaultCellStyle.ForeColor = Ink; view.ColumnHeadersDefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
    }

    static void StyleButton(Button b, Color color) { b.BackColor = color; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0; b.Font = new Font("Yu Gothic UI", 10, FontStyle.Bold); b.Cursor = Cursors.Hand; }

    void LoadData()
    {
        try { if (File.Exists(dataPath)) data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(dataPath)) ?? new(); }
        catch (Exception ex) { MessageBox.Show($"保存データを読み込めませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButtons.OK, MessageBoxIcon.Warning); data = new(); }
    }
    void SaveData()
    {
        try { File.WriteAllText(dataPath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { MessageBox.Show($"データを保存できませんでした。\n{ex.Message}", "保存エラー", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    void StartWork()
    {
        var task = taskBox.Text.Trim();
        if (task.Length == 0) { MessageBox.Show("タスク名を入力または選択してください。", "タスク未選択", MessageBoxButtons.OK, MessageBoxIcon.Information); taskBox.Focus(); return; }
        if (data.Active != null)
        {
            if (data.Active.SegmentStart is null) data.Active.SegmentStart = DateTime.Now;
        }
        else data.Active = new ActiveWork { Task = task, FirstStart = DateTime.Now, SegmentStart = DateTime.Now };
        SaveData(); RefreshAll();
    }
    void PauseWork()
    {
        if (data.Active is not { SegmentStart: not null } active) return;
        AccumulateSegment(active, DateTime.Now); active.SegmentStart = null; SaveData(); RefreshAll();
    }
    void FinishWork()
    {
        if (data.Active is not { } active) return;
        var end = DateTime.Now;
        if (active.SegmentStart is not null) AccumulateSegment(active, end);
        if (active.CompletedSeconds > 0)
            data.Entries.Add(new WorkEntry { Task = active.Task, Start = active.FirstStart, End = end, DurationSeconds = active.CompletedSeconds });
        data.Active = null; SaveData(); RefreshAll();
    }
    void AccumulateSegment(ActiveWork active, DateTime end)
    {
        var start = active.SegmentStart!.Value;
        active.CompletedSeconds += Math.Max(0, (end - start).TotalSeconds);
    }
    void DeleteSelectedEntry()
    {
        if (grid.SelectedRows.Count == 0 || grid.SelectedRows[0].Index < 0) return;
        var visible = data.Entries.Where(e => e.Start.Date == dayPicker.Value.Date).OrderByDescending(e => e.Start).ToList();
        var index = grid.SelectedRows[0].Index;
        if (index >= visible.Count) return;
        var entry = visible[index];
        if (MessageBox.Show($"「{entry.Task}」の作業履歴を削除しますか？", "履歴の削除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        data.Entries.Remove(entry); SaveData(); RefreshAll();
    }
    void RefreshAll()
    {
        var tasks = data.Entries.Select(e => e.Task).Append(data.Active?.Task ?? "").Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(t => t, StringComparer.CurrentCulture).ToList();
        taskBox.Items.Clear(); taskBox.Items.AddRange(tasks.Cast<object>().ToArray());
        if (data.Active != null) taskBox.Text = data.Active.Task;
        bool has = data.Active != null;
        bool running = data.Active?.SegmentStart != null;
        taskBox.Enabled = !has; startButton.Enabled = !running; startButton.Text = has ? "▶  再開" : "▶  開始"; pauseButton.Enabled = running; finishButton.Enabled = has;
        statusLabel.Text = !has ? "タスクを入力または選択してください" : running ? $"作業中  ·  {data.Active!.Task}" : $"中断中  ·  {data.Active!.Task}（開始ボタンで再開）";
        statusLabel.ForeColor = running ? Green : has ? Color.FromArgb(180, 83, 9) : Muted;
        RefreshClock(); RefreshHistory();
    }
    void RefreshClock()
    {
        var active = data.Active;
        var secs = active == null ? 0 : active.CompletedSeconds + (active.SegmentStart is DateTime start ? Math.Max(0, (DateTime.Now - start).TotalSeconds) : 0);
        var ts = TimeSpan.FromSeconds(secs); timerLabel.Text = $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
        RefreshTaskTotals(dayPicker.Value.Date);
    }
    void RefreshTaskTotals(DateTime day)
    {
        if (taskTotalsGrid.Columns.Count == 0) return;
        var totals = data.Entries.Where(e => e.Start.Date == day)
            .GroupBy(e => e.Task, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Task: g.Key, Seconds: g.Sum(e => e.Seconds)))
            .ToDictionary(x => x.Task, x => x.Seconds, StringComparer.CurrentCultureIgnoreCase);
        var active = data.Active;
        if (active != null && active.FirstStart.Date == day)
        {
            var current = active.CompletedSeconds + (active.SegmentStart is DateTime start ? Math.Max(0, (DateTime.Now - start).TotalSeconds) : 0);
            totals[active.Task] = totals.GetValueOrDefault(active.Task) + current;
        }
        taskTotalsGrid.Rows.Clear();
        foreach (var item in totals.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.CurrentCulture))
        {
            var t = TimeSpan.FromSeconds(item.Value);
            taskTotalsGrid.Rows.Add(item.Key, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}");
        }
        var roundedMinutes = (long)Math.Ceiling(totals.Values.Sum() / 60.0);
        todayLabel.Text = $"{roundedMinutes / 60}時間 {roundedMinutes % 60:00}分";
    }
    void RefreshHistory()
    {
        if (grid.Columns.Count == 0) return;
        var day = dayPicker.Value.Date;
        var rows = data.Entries.Where(e => e.Start.Date == day).OrderByDescending(e => e.Start).ToList();
        grid.Rows.Clear();
        foreach (var e in rows) { var t = TimeSpan.FromSeconds(e.Seconds); grid.Rows.Add(e.Task, e.Start.ToString("HH:mm"), e.End.ToString("HH:mm"), $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}"); }
    }
}

