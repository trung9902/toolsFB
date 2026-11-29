using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

public class fUnifiedInbox : Form
{
    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

    private Panel pnlHeader;
    private Label lblTitle;
    private Button btnClose;
    private Button btnMinimize;

    // Cột 1: Danh sách Tài khoản & Page
    private Panel pnlCol1;
    private Label lblCol1Header;
    private ComboBox cboFilterAccType;
    private ListBox lstAccounts;

    // Cột 2: Danh sách Khách hàng / Hội thoại
    private Panel pnlCol2;
    private TextBox txtSearchThread;
    private Button btnRefreshThreads;
    private ListBox lstThreads;

    // Cột 3: Khung Chat Chi tiết
    private Panel pnlCol3;
    private Panel pnlChatHeader;
    private Label lblChatCustomerName;
    private Label lblChatStatus;
    private Button btnOpenCustomerFb;
    private Panel pnlChatHistory;
    private Panel pnlQuickReplies;
    private Panel pnlChatInput;
    private TextBox txtMessageInput;
    private Button btnSend;
    private Button btnAIReply;

    private List<InboxThreadItem> _currentThreads = new List<InboxThreadItem>();
    private InboxThreadItem _selectedThread = null;

    public fUnifiedInbox()
    {
        InitializeComponent();
        this.Load += async (s, e) => await LoadInitialDataAsync();
    }

    private void InitializeComponent()
    {
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.Size = new Size(1200, 750);
        this.BackColor = Color.FromArgb(248, 250, 252);
        this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point, 0);

        // Panel chính có viền bao
        Panel pnlMainBorder = new Panel
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(248, 250, 252)
        };
        this.Controls.Add(pnlMainBorder);

        // 1. HEADER
        pnlHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.White
        };
        pnlHeader.MouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        };
        pnlHeader.Paint += (s, e) =>
        {
            using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
            {
                e.Graphics.DrawLine(pen, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
            }
        };

        lblTitle = new Label
        {
            Text = "💬 HỘP THƯ HỢP NHẤT - UNIFIED INBOX (PROFILE & FANPAGE)",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 23, 42),
            Location = new Point(14, 11),
            AutoSize = true
        };
        lblTitle.MouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        };

        btnClose = new Button
        {
            Text = "✕",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(100, 116, 139),
            FlatStyle = FlatStyle.Flat,
            Size = new Size(34, 30),
            Location = new Point(pnlHeader.Width - 40, 7),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Cursor = Cursors.Hand
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += (s, e) => this.Close();

        btnMinimize = new Button
        {
            Text = "—",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(100, 116, 139),
            FlatStyle = FlatStyle.Flat,
            Size = new Size(34, 30),
            Location = new Point(pnlHeader.Width - 76, 7),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Cursor = Cursors.Hand
        };
        btnMinimize.FlatAppearance.BorderSize = 0;
        btnMinimize.Click += (s, e) => this.WindowState = FormWindowState.Minimized;

        pnlHeader.Controls.Add(lblTitle);
        pnlHeader.Controls.Add(btnMinimize);
        pnlHeader.Controls.Add(btnClose);
        pnlMainBorder.Controls.Add(pnlHeader);

        // KHUNG CHỨA 3 CỘT
        Panel pnlBody = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(248, 250, 252)
        };
        pnlMainBorder.Controls.Add(pnlBody);
        pnlBody.BringToFront();

        // --- CỘT 1: TÀI KHOẢN (260px) ---
        pnlCol1 = new Panel
        {
            Dock = DockStyle.Left,
            Width = 260,
            BackColor = Color.White,
            Padding = new Padding(10)
        };
        pnlCol1.Paint += (s, e) =>
        {
            using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
            {
                e.Graphics.DrawLine(pen, pnlCol1.Width - 1, 0, pnlCol1.Width - 1, pnlCol1.Height);
            }
        };

        lblCol1Header = new Label
        {
            Text = "Tài khoản quản lý",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 41, 59),
            Dock = DockStyle.Top,
            Height = 26
        };

        cboFilterAccType = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9.5f),
            Height = 28
        };
        cboFilterAccType.Items.AddRange(new object[] { "Tất cả tài khoản", "Chỉ nick cá nhân", "Chỉ Fanpage" });
        cboFilterAccType.SelectedIndex = 0;
        cboFilterAccType.SelectedIndexChanged += async (s, e) => await FilterThreadsAsync();

        lstAccounts = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ItemHeight = 36,
            Font = new Font("Segoe UI", 9.5f),
            DrawMode = DrawMode.OwnerDrawFixed
        };
        lstAccounts.DrawItem += LstAccounts_DrawItem;
        lstAccounts.SelectedIndexChanged += async (s, e) => await FilterThreadsAsync();

        pnlCol1.Controls.Add(lstAccounts);
        pnlCol1.Controls.Add(cboFilterAccType);
        pnlCol1.Controls.Add(lblCol1Header);

        // --- CỘT 2: CUỘC HỘI THOẠI (320px) ---
        pnlCol2 = new Panel
        {
            Dock = DockStyle.Left,
            Width = 320,
            BackColor = Color.FromArgb(250, 252, 255),
            Padding = new Padding(10)
        };
        pnlCol2.Paint += (s, e) =>
        {
            using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
            {
                e.Graphics.DrawLine(pen, pnlCol2.Width - 1, 0, pnlCol2.Width - 1, pnlCol2.Height);
            }
        };

        Panel pnlSearch = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36
        };
        txtSearchThread = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(71, 85, 105)
        };
        txtSearchThread.TextChanged += async (s, e) => await FilterThreadsAsync();

        btnRefreshThreads = new Button
        {
            Text = "🔄",
            Dock = DockStyle.Right,
            Width = 36,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        btnRefreshThreads.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        btnRefreshThreads.Click += async (s, e) => await LoadInitialDataAsync();

        pnlSearch.Controls.Add(txtSearchThread);
        pnlSearch.Controls.Add(btnRefreshThreads);

        lstThreads = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            ItemHeight = 64,
            Font = new Font("Segoe UI", 9.5f),
            DrawMode = DrawMode.OwnerDrawFixed,
            BackColor = Color.FromArgb(250, 252, 255)
        };
        lstThreads.DrawItem += LstThreads_DrawItem;
        lstThreads.SelectedIndexChanged += async (s, e) => await SelectThreadAsync();

        pnlCol2.Controls.Add(lstThreads);
        pnlCol2.Controls.Add(pnlSearch);

        // --- CỘT 3: KHUNG CHAT CHI TIẾT (Fill) ---
        pnlCol3 = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White
        };

        // Chat Header
        pnlChatHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 60,
            BackColor = Color.White,
            Padding = new Padding(16, 10, 16, 10)
        };
        pnlChatHeader.Paint += (s, e) =>
        {
            using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
            {
                e.Graphics.DrawLine(pen, 0, pnlChatHeader.Height - 1, pnlChatHeader.Width, pnlChatHeader.Height - 1);
            }
        };

        lblChatCustomerName = new Label
        {
            Text = "Chọn một cuộc trò chuyện để bắt đầu",
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 23, 42),
            Location = new Point(16, 10),
            AutoSize = true
        };
        lblChatStatus = new Label
        {
            Text = "Trực chat hợp nhất đa tài khoản",
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(100, 116, 139),
            Location = new Point(17, 34),
            AutoSize = true
        };

        btnOpenCustomerFb = new Button
        {
            Text = "🔗 Mở Facebook khách",
            Size = new Size(160, 32),
            Dock = DockStyle.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(241, 245, 249),
            ForeColor = Color.FromArgb(30, 41, 59),
            Cursor = Cursors.Hand
        };
        btnOpenCustomerFb.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        btnOpenCustomerFb.Click += (s, e) =>
        {
            if (_selectedThread != null && !string.IsNullOrEmpty(_selectedThread.CustomerId))
            {
                System.Diagnostics.Process.Start($"https://www.facebook.com/{_selectedThread.CustomerId}");
            }
        };

        pnlChatHeader.Controls.Add(btnOpenCustomerFb);
        pnlChatHeader.Controls.Add(lblChatCustomerName);
        pnlChatHeader.Controls.Add(lblChatStatus);

        // Chat Input Panel (Bottom)
        pnlChatInput = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            BackColor = Color.White,
            Padding = new Padding(14, 10, 14, 10)
        };
        pnlChatInput.Paint += (s, e) =>
        {
            using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1f))
            {
                e.Graphics.DrawLine(pen, 0, 0, pnlChatInput.Width, 0);
            }
        };

        txtMessageInput = new TextBox
        {
            Multiline = true,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10f),
            BorderStyle = BorderStyle.FixedSingle
        };
        txtMessageInput.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                BtnSend_Click(s, e);
            }
        };

        Panel pnlInputBtns = new Panel
        {
            Dock = DockStyle.Right,
            Width = 190,
            Padding = new Padding(8, 0, 0, 0)
        };

        btnSend = new Button
        {
            Text = "Gửi (Enter)",
            Dock = DockStyle.Top,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnSend.FlatAppearance.BorderSize = 0;
        btnSend.Click += BtnSend_Click;

        btnAIReply = new Button
        {
            Text = "✨ Gợi ý AI",
            Dock = DockStyle.Bottom,
            Height = 26,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(243, 232, 255),
            ForeColor = Color.FromArgb(126, 34, 206),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnAIReply.FlatAppearance.BorderColor = Color.FromArgb(216, 180, 254);
        btnAIReply.Click += BtnAIReply_Click;

        pnlInputBtns.Controls.Add(btnAIReply);
        pnlInputBtns.Controls.Add(btnSend);
        pnlChatInput.Controls.Add(txtMessageInput);
        pnlChatInput.Controls.Add(pnlInputBtns);

        // Quick Replies Panel (Gợi ý câu trả lời nhanh)
        pnlQuickReplies = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            BackColor = Color.FromArgb(248, 250, 252),
            Padding = new Padding(12, 4, 12, 4)
        };
        AddQuickReplyButton("Chào bạn!", "Dạ shop chào bạn! Shop có thể hỗ trợ gì cho bạn ạ?");
        AddQuickReplyButton("Báo giá mẫu", "Dạ sản phẩm bên em đang có ưu đãi giảm giá tốt hôm nay, shop gửi bạn chi tiết nhé ạ!");
        AddQuickReplyButton("Bảo hành 12T", "Dạ sản phẩm bảo hành chính hãng 12 tháng, lỗi 1 đổi 1 trong 30 ngày đầu ạ!");
        AddQuickReplyButton("Hỏi SĐT", "Bạn cho shop xin SĐT và địa chỉ để nhân viên tư vấn gọi hỗ trợ ngay nhé!");

        // Chat History Panel (AutoScroll)
        pnlChatHistory = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.FromArgb(248, 250, 252),
            Padding = new Padding(16)
        };

        // Đặt các control vào Cột 3 theo đúng thứ tự Z-order Dock WinForms (Fill -> Bottom -> Top)
        pnlCol3.Controls.Add(pnlChatHistory);   // Dock = Fill
        pnlCol3.Controls.Add(pnlQuickReplies);  // Dock = Bottom
        pnlCol3.Controls.Add(pnlChatInput);     // Dock = Bottom
        pnlCol3.Controls.Add(pnlChatHeader);    // Dock = Top

        // Đặt 3 Cột vào pnlBody theo đúng thứ tự Z-order Dock WinForms: Cột 3 (Fill), Cột 2 (Left), Cột 1 (Left ngoài cùng)
        pnlBody.Controls.Add(pnlCol3); // Dock = Fill
        pnlBody.Controls.Add(pnlCol2); // Dock = Left (ở giữa)
        pnlBody.Controls.Add(pnlCol1); // Dock = Left (ngoài cùng bên trái)
    }

    private void AddQuickReplyButton(string label, string fullText)
    {
        Button btn = new Button
        {
            Text = label,
            Dock = DockStyle.Left,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 8.5f),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 0)
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(226, 232, 240);
        btn.Click += (s, e) =>
        {
            txtMessageInput.Text = fullText;
            txtMessageInput.Focus();
            txtMessageInput.SelectionStart = txtMessageInput.Text.Length;
        };
        pnlQuickReplies.Controls.Add(btn);
    }

    private async Task LoadInitialDataAsync()
    {
        await Task.Run(() =>
        {
            UnifiedInboxDB.InitDatabase();
        });

        // Nạp danh sách accounts
        lstAccounts.Items.Clear();
        lstAccounts.Items.Add("Tất cả tài khoản");
        var allThreads = UnifiedInboxDB.GetThreads();
        var distinctAccs = allThreads.Select(t => t.AccountName + " (" + t.AccountUid + ")").Distinct().ToList();
        foreach (var acc in distinctAccs)
        {
            lstAccounts.Items.Add(acc);
        }
        if (lstAccounts.Items.Count > 0) lstAccounts.SelectedIndex = 0;

        await FilterThreadsAsync();
    }

    private async Task FilterThreadsAsync()
    {
        string selectedAccUid = null;
        if (lstAccounts.SelectedIndex > 0)
        {
            string itemStr = lstAccounts.SelectedItem.ToString();
            var match = System.Text.RegularExpressions.Regex.Match(itemStr, @"\((\d+)\)");
            if (match.Success) selectedAccUid = match.Groups[1].Value;
        }

        string kw = txtSearchThread.Text.Trim();
        _currentThreads = await Task.Run(() => UnifiedInboxDB.GetThreads(selectedAccUid, kw));

        // Lọc theo loại (Page hay Profile)
        int filterType = cboFilterAccType.SelectedIndex;
        if (filterType == 1)
        {
            _currentThreads = _currentThreads.Where(t => !t.IsPage).ToList();
        }
        else if (filterType == 2)
        {
            _currentThreads = _currentThreads.Where(t => t.IsPage).ToList();
        }

        lstThreads.Items.Clear();
        foreach (var t in _currentThreads)
        {
            lstThreads.Items.Add(t);
        }

        if (lstThreads.Items.Count > 0)
        {
            lstThreads.SelectedIndex = 0;
        }
        else
        {
            _selectedThread = null;
            lblChatCustomerName.Text = "Không có cuộc hội thoại nào";
            lblChatStatus.Text = "";
            pnlChatHistory.Controls.Clear();
        }
    }

    private async Task SelectThreadAsync()
    {
        if (lstThreads.SelectedItem is InboxThreadItem item)
        {
            _selectedThread = item;
            lblChatCustomerName.Text = item.CustomerName + (item.IsPage ? " [Fanpage]" : " [Nick cá nhân]");
            lblChatStatus.Text = $"Tài khoản trực: {item.AccountName} ({item.AccountUid}) | Cập nhật: {item.UpdatedTime}";
            
            UnifiedInboxDB.MarkThreadAsRead(item.ThreadId);
            item.UnreadCount = 0;
            lstThreads.Invalidate();

            await RenderChatMessagesAsync(item.ThreadId);
        }
    }

    private async Task RenderChatMessagesAsync(string threadId)
    {
        var msgs = await Task.Run(() => UnifiedInboxDB.GetMessages(threadId));
        pnlChatHistory.SuspendLayout();
        pnlChatHistory.Controls.Clear();

        int currentY = 10;
        foreach (var m in msgs)
        {
            Panel bubble = CreateMessageBubble(m, pnlChatHistory.ClientSize.Width);
            bubble.Location = new Point(m.IsOutgoing ? pnlChatHistory.ClientSize.Width - bubble.Width - 30 : 16, currentY);
            pnlChatHistory.Controls.Add(bubble);
            currentY += bubble.Height + 10;
        }

        pnlChatHistory.ResumeLayout();
        pnlChatHistory.AutoScrollPosition = new Point(0, pnlChatHistory.VerticalScroll.Maximum);
    }

    private Panel CreateMessageBubble(InboxMessageItem m, int containerWidth)
    {
        int maxBubbleWidth = Math.Max(260, (int)(containerWidth * 0.65));
        Panel pnl = new Panel
        {
            BackColor = m.IsOutgoing ? Color.FromArgb(37, 99, 235) : Color.FromArgb(241, 245, 249),
            Padding = new Padding(12, 8, 12, 8),
            AutoSize = false
        };

        Label lblSender = new Label
        {
            Text = m.SenderName,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            ForeColor = m.IsOutgoing ? Color.FromArgb(219, 234, 254) : Color.FromArgb(100, 116, 139),
            Dock = DockStyle.Top,
            AutoSize = true
        };

        Label lblBody = new Label
        {
            Text = m.Body,
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = m.IsOutgoing ? Color.White : Color.FromArgb(15, 23, 42),
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(maxBubbleWidth - 24, 0)
        };

        Label lblTime = new Label
        {
            Text = m.Timestamp,
            Font = new Font("Segoe UI", 7.5f),
            ForeColor = m.IsOutgoing ? Color.FromArgb(191, 219, 254) : Color.FromArgb(148, 163, 184),
            Dock = DockStyle.Bottom,
            AutoSize = true
        };

        pnl.Controls.Add(lblTime);
        pnl.Controls.Add(lblBody);
        pnl.Controls.Add(lblSender);

        // Tính toán kích thước panel
        int bubbleWidth = Math.Max(180, Math.Min(maxBubbleWidth, lblBody.PreferredWidth + 30));
        int bubbleHeight = lblSender.PreferredHeight + lblBody.PreferredHeight + lblTime.PreferredHeight + 24;
        pnl.Size = new Size(bubbleWidth, bubbleHeight);

        return pnl;
    }

    private async void BtnSend_Click(object sender, EventArgs e)
    {
        string text = txtMessageInput.Text.Trim();
        if (string.IsNullOrEmpty(text) || _selectedThread == null) return;

        btnSend.Enabled = false;
        try
        {
            // Lưu và gửi
            await Task.Run(() =>
            {
                UnifiedInboxDB.SaveOutgoingMessage(_selectedThread.ThreadId, _selectedThread.AccountUid, _selectedThread.AccountName, text);
            });

            txtMessageInput.Clear();
            await RenderChatMessagesAsync(_selectedThread.ThreadId);
            await FilterThreadsAsync();
        }
        finally
        {
            btnSend.Enabled = true;
            txtMessageInput.Focus();
        }
    }

    private void BtnAIReply_Click(object sender, EventArgs e)
    {
        if (_selectedThread == null) return;
        string suggestion = FacebookUnifiedInboxHelper.GenerateAIReply(_selectedThread.Snippet);
        txtMessageInput.Text = suggestion;
        txtMessageInput.Focus();
        txtMessageInput.SelectionStart = txtMessageInput.Text.Length;
    }

    // Vẽ mục danh sách tài khoản
    private void LstAccounts_DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        e.DrawBackground();
        bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        string text = lstAccounts.Items[e.Index].ToString();

        using (var brush = new SolidBrush(isSelected ? Color.FromArgb(37, 99, 235) : Color.White))
        {
            e.Graphics.FillRectangle(brush, e.Bounds);
        }

        using (var textBrush = new SolidBrush(isSelected ? Color.White : Color.FromArgb(30, 41, 59)))
        {
            e.Graphics.DrawString(text, this.Font, textBrush, e.Bounds.X + 8, e.Bounds.Y + 8);
        }
    }

    // Vẽ mục danh sách cuộc hội thoại
    private void LstThreads_DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || !(lstThreads.Items[e.Index] is InboxThreadItem item)) return;
        e.DrawBackground();
        bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        using (var bgBrush = new SolidBrush(isSelected ? Color.FromArgb(239, 246, 255) : Color.White))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
        }

        // Tên khách hàng
        Font nameFont = new Font("Segoe UI", 9.5f, item.UnreadCount > 0 ? FontStyle.Bold : FontStyle.Regular);
        Brush nameBrush = new SolidBrush(Color.FromArgb(15, 23, 42));
        e.Graphics.DrawString(item.CustomerName, nameFont, nameBrush, e.Bounds.X + 12, e.Bounds.Y + 8);

        // Tin nhắn xem trước (Snippet)
        string snippet = item.Snippet ?? "";
        if (snippet.Length > 36) snippet = snippet.Substring(0, 36) + "...";
        Font snipFont = new Font("Segoe UI", 8.5f, item.UnreadCount > 0 ? FontStyle.Bold : FontStyle.Regular);
        Brush snipBrush = new SolidBrush(item.UnreadCount > 0 ? Color.FromArgb(30, 41, 59) : Color.FromArgb(100, 116, 139));
        e.Graphics.DrawString(snippet, snipFont, snipBrush, e.Bounds.X + 12, e.Bounds.Y + 30);

        // Badge chưa đọc
        if (item.UnreadCount > 0)
        {
            using (var badgeBrush = new SolidBrush(Color.FromArgb(239, 68, 68)))
            {
                e.Graphics.FillEllipse(badgeBrush, e.Bounds.Right - 28, e.Bounds.Y + 20, 18, 18);
            }
            using (var whiteBrush = new SolidBrush(Color.White))
            {
                Font badgeFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);
                e.Graphics.DrawString(item.UnreadCount.ToString(), badgeFont, whiteBrush, e.Bounds.Right - 24, e.Bounds.Y + 22);
            }
        }

        // Đường kẻ phân cách viền mỏng
        using (var linePen = new Pen(Color.FromArgb(241, 245, 249), 1f))
        {
            e.Graphics.DrawLine(linePen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }
    }
}
