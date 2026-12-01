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
        MinimumSize = new Size(1000, 860);
        Size = new Size(1100, 900);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 336));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill };
        var title = new Label { Text = "作業時間トラッカー", Font = new Font("Yu Gothic UI", 21, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(0, 0) };
        var subtitle = new Label { Text = "タスクごとの時間を記録して、毎日の作業を見える化", Font = new Font("Yu Gothic UI", 10), ForeColor = Muted, AutoSize = true, Location = new Point(2, 39) };
        header.Controls.Add(title); header.Controls.Add(subtitle); root.Controls.Add(header, 0, 0);

        var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(22) };
        card.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, Border, ButtonBorderStyle.Solid);
        root.Controls.Add(card, 0, 1);
        var workLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        workLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); workLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        card.Controls.Add(workLayout);
        var taskPanel = new Panel { Dock = DockStyle.Fill };
        var taskCaption = new Label { Text = "作業するタスク", ForeColor = Ink, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Location = new Point(2, 5) };
        taskPanel.Controls.Add(taskCaption);
        taskBox.Location = new Point(0, 34); taskBox.Size = new Size(340, 36); taskBox.Anchor = AnchorStyles.Top | AnchorStyles.Left; taskBox.DropDownWidth = 360; taskBox.Font = new Font(Font.FontFamily, 11); taskBox.DropDownStyle = ComboBoxStyle.DropDown; taskBox.AutoCompleteMode = AutoCompleteMode.SuggestAppend; taskBox.AutoCompleteSource = AutoCompleteSource.ListItems;
        taskPanel.Controls.Add(taskBox);
        workLayout.Controls.Add(taskPanel, 0, 0);

        var timerPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12, 0, 4, 0) };
        timerPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        timerPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        timerPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        timerLabel.Text = "00:00:00"; timerLabel.Font = new Font("Yu Gothic UI", 38, FontStyle.Bold); timerLabel.ForeColor = Ink; timerLabel.AutoSize = false; timerLabel.Dock = DockStyle.Fill; timerLabel.TextAlign = ContentAlignment.MiddleLeft; timerLabel.Margin = Padding.Empty; timerPanel.Controls.Add(timerLabel, 0, 0);
        statusLabel.Text = "タスクを入力または選択してください"; statusLabel.Font = new Font(Font.FontFamily, 9); statusLabel.ForeColor = Muted; statusLabel.AutoSize = false; statusLabel.Dock = DockStyle.Fill; statusLabel.TextAlign = ContentAlignment.MiddleLeft; statusLabel.Margin = new Padding(4, 0, 0, 0); timerPanel.Controls.Add(statusLabel, 0, 1);
        var workButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
        startButton.Text = "▶  開始"; startButton.Size = new Size(124, 38); startButton.Margin = new Padding(0, 4, 10, 0); StyleButton(startButton, Blue); startButton.Click += (_, _) => StartWork(); workButtons.Controls.Add(startButton);
        pauseButton.Text = "⏸  中断"; pauseButton.Size = new Size(124, 38); pauseButton.Margin = new Padding(0, 4, 10, 0); StyleButton(pauseButton, Color.FromArgb(75, 85, 99)); pauseButton.Click += (_, _) => PauseWork(); workButtons.Controls.Add(pauseButton);
        finishButton.Text = "■  終了"; finishButton.Size = new Size(124, 38); finishButton.Margin = new Padding(0, 4, 0, 0); StyleButton(finishButton, Green); finishButton.Click += (_, _) => FinishWork(); workButtons.Controls.Add(finishButton);
        timerPanel.Controls.Add(workButtons, 0, 2);
        workLayout.Controls.Add(timerPanel, 1, 0);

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
        taskTotalsGrid.RowTemplate.Height = 26;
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
        var orderedTotals = totals.OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        var rowsMatch = taskTotalsGrid.Rows.Count == orderedTotals.Count;
        if (rowsMatch)
        {
            for (var i = 0; i < orderedTotals.Count; i++)
            {
                if (!StringComparer.CurrentCultureIgnoreCase.Equals(
                        Convert.ToString(taskTotalsGrid.Rows[i].Cells[0].Value), orderedTotals[i].Key))
                {
                    rowsMatch = false;
                    break;
                }
            }
        }

        if (rowsMatch)
        {
            for (var i = 0; i < orderedTotals.Count; i++)
            {
                var t = TimeSpan.FromSeconds(orderedTotals[i].Value);
                taskTotalsGrid.Rows[i].Cells[1].Value = $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
            }
        }
        else
        {
            var firstVisibleRow = taskTotalsGrid.Rows.Count > 0 ? taskTotalsGrid.FirstDisplayedScrollingRowIndex : 0;
            var selectedTask = taskTotalsGrid.SelectedRows.Count > 0
                ? Convert.ToString(taskTotalsGrid.SelectedRows[0].Cells[0].Value)
                : null;
            taskTotalsGrid.Rows.Clear();
            foreach (var item in orderedTotals)
            {
                var t = TimeSpan.FromSeconds(item.Value);
                taskTotalsGrid.Rows.Add(item.Key, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}");
            }
            if (taskTotalsGrid.Rows.Count > 0)
            {
                taskTotalsGrid.FirstDisplayedScrollingRowIndex = Math.Clamp(firstVisibleRow, 0, taskTotalsGrid.Rows.Count - 1);
                if (!string.IsNullOrEmpty(selectedTask))
                {
                    var selectedRow = taskTotalsGrid.Rows.Cast<DataGridViewRow>()
                        .FirstOrDefault(row => StringComparer.CurrentCultureIgnoreCase.Equals(
                            Convert.ToString(row.Cells[0].Value), selectedTask));
                    if (selectedRow != null) selectedRow.Selected = true;
                }
            }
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

