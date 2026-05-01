using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices; // 외부 API 사용을 위해 필수

namespace WinFormsApp1
{
    public partial class Form1 : Form
    {
        // --- [ 윈도우 제어용 외부 API ] ---
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd); // 특정 창을 맨 앞으로 가져옴

        // 시스템 파일 및 데이터 경로
        private readonly string hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
        private HashSet<string> blockProcessSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steam", "steamwebhelper" };
        private List<string> blockWebsites = new List<string> {
            "youtube.com", "dcinside.com", "instagram.com", "facebook.com", "tiktok.com", "netflix.com", "twitch.tv", "chzzk.naver.com"
        };

        private const string BlockAppsFile = "block_apps.txt";
        private const string BlockSitesFile = "block_sites.txt";

        private DateTime startTime;
        private int targetMinutes = 0;

        private RadioButton rdo30, rdo60, rdo90, rdoInfinity;

        public Form1()
        {
            InitializeComponent();
            CreateTimeSelectionUI();
            ApplyCustomDesign();

            timer1.Tick += new EventHandler(timer1_Tick);

            if (!CheckAdministrator())
            {
                MessageBox.Show("관리자 권한으로 실행해야 '탭 닫기' 및 '사이트 차단'이 작동합니다!", "권한 알림");
            }

            LoadData();
            UpdateListBox();

            timer1.Interval = 1000; // 1초 간격 감시
            label1.Text = "상태: 대기 중";
            label2.Text = "00:00:00";
        }

        // --- [ 핵심 감시 로직 ] ---
        private void timer1_Tick(object sender, EventArgs e)
        {
            TimeSpan elapsed = DateTime.Now - startTime;
            label2.Text = elapsed.ToString(@"hh\:mm\:ss");

            if (targetMinutes > 0 && elapsed.TotalMinutes >= targetMinutes)
            {
                StopFocusMode();
                return;
            }

            Process[] allProcs = Process.GetProcesses();
            foreach (var proc in allProcs)
            {
                try
                {
                    string pName = proc.ProcessName.ToLower();

                    // 1. 브라우저 감시 (탭 골라 끄기)
                    if (pName.Contains("chrome") || pName.Contains("msedge") || pName.Contains("whale"))
                    {
                        string title = proc.MainWindowTitle.ToLower();
                        // 창 제목에 차단 키워드가 포함되어 있다면
                        if (!string.IsNullOrEmpty(title) && blockWebsites.Any(site => title.Contains(site.Split('.')[0])))
                        {
                            IntPtr handle = proc.MainWindowHandle;
                            if (handle != IntPtr.Zero)
                            {
                                SetForegroundWindow(handle); // 해당 창 활성화
                                SendKeys.SendWait("^{w}");   // Ctrl + W 전송 (현재 탭만 닫기)
                            }
                        }
                    }
                    // 2. 일반 앱/게임 차단
                    else if (blockProcessSet.Contains(pName) || pName.Contains("steam"))
                    {
                        proc.Kill();
                    }
                }
                catch { }
            }
        }

        // --- [ 버튼 및 UI 이벤트 ] ---
        private void button1_Click(object sender, EventArgs e) // 집중 시작
        {
            if (!CheckAdministrator()) return;

            targetMinutes = rdo30.Checked ? 30 : rdo60.Checked ? 60 : rdo90.Checked ? 90 : 0;

            try
            {
                BlockWebsites(); // DNS 차단 (새로운 접속 시도 원천 봉쇄)
                FlushDNS();

                // ★ KillBrowsers()를 호출하지 않음 (기존 작업 및 AI 탭 보호)

                startTime = DateTime.Now;
                timer1.Start();

                label1.Text = "AI 협업 집중 모드 가동 중";
                label1.ForeColor = Color.OrangeRed;
                button1.Enabled = false;
                SetUIEnabled(false);
            }
            catch (Exception ex) { MessageBox.Show("시작 오류: " + ex.Message); }
        }

        private void button3_Click(object sender, EventArgs e) // 추가
        {
            string input = textBox1.Text.Trim().ToLower();
            if (string.IsNullOrEmpty(input)) return;

            if (input.Contains("."))
            {
                if (!blockWebsites.Contains(input))
                {
                    blockWebsites.Add(input);
                    if (!input.StartsWith("www.")) blockWebsites.Add("www." + input);
                }
            }
            else
            {
                blockProcessSet.Add(input);
            }
            SaveData(); UpdateListBox(); textBox1.Clear();
        }

        private void button4_Click(object sender, EventArgs e) // 삭제
        {
            if (listBox1.SelectedItem == null) return;
            string selected = listBox1.SelectedItem.ToString();
            if (selected.StartsWith("-") || string.IsNullOrEmpty(selected)) return;

            blockProcessSet.Remove(selected);
            blockWebsites.Remove(selected);
            blockWebsites.Remove("www." + selected);

            SaveData(); UpdateListBox();
        }

        // --- [ 데이터 관리 및 시스템 제어 ] ---
        private void SaveData()
        {
            File.WriteAllLines(BlockAppsFile, blockProcessSet);
            File.WriteAllLines(BlockSitesFile, blockWebsites);
        }
        private void LoadData()
        {
            if (File.Exists(BlockAppsFile)) foreach (var l in File.ReadAllLines(BlockAppsFile)) if (!string.IsNullOrEmpty(l)) blockProcessSet.Add(l);
            if (File.Exists(BlockSitesFile)) blockWebsites = File.ReadAllLines(BlockSitesFile).ToList();
        }
        private void UpdateListBox()
        {
            listBox1.Items.Clear();
            listBox1.Items.Add("-- [차단 앱] --");
            foreach (var a in blockProcessSet) listBox1.Items.Add(a);
            listBox1.Items.Add("");
            listBox1.Items.Add("-- [차단 웹] --");
            foreach (var w in blockWebsites) listBox1.Items.Add(w);
        }
        private void BlockWebsites()
        {
            var lines = File.ReadAllLines(hostsPath).ToList();
            foreach (var s in blockWebsites) if (!lines.Any(l => l.Contains(s))) lines.Add($"127.0.0.1 {s}");
            File.WriteAllLines(hostsPath, lines);
        }
        private void UnblockWebsites()
        {
            if (!File.Exists(hostsPath)) return;
            var lines = File.ReadAllLines(hostsPath).Where(l => !blockWebsites.Any(s => l.Contains(s))).ToList();
            File.WriteAllLines(hostsPath, lines);
        }
        private void FlushDNS() { try { Process.Start(new ProcessStartInfo("ipconfig", "/flushdns") { CreateNoWindow = true, UseShellExecute = false }); } catch { } }
        private void StopFocusMode()
        {
            timer1.Stop(); UnblockWebsites(); FlushDNS();
            label1.Text = "목표 달성! 휴식하세요."; label1.ForeColor = Color.LimeGreen;
            button1.Enabled = true; SetUIEnabled(true);
            MessageBox.Show("고생하셨습니다! AI와 함께 훌륭한 성과를 내셨군요.");
        }
        private void SetUIEnabled(bool en)
        {
            rdo30.Enabled = en; rdo60.Enabled = en; rdo90.Enabled = en; rdoInfinity.Enabled = en;
            button4.Visible = en;
        }

        // --- [ 디자인 설정 ] ---
        private void ApplyCustomDesign()
        {
            this.Text = "FocusGuard v1.5 (Smart Tab)";
            this.BackColor = Color.FromArgb(30, 30, 30);
            this.Size = new Size(320, 600);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.StartPosition = FormStartPosition.CenterScreen;

            label1.Location = new Point(12, 15); label1.Size = new Size(280, 30);
            label1.ForeColor = Color.White; label1.TextAlign = ContentAlignment.MiddleCenter;
            label1.Font = new Font("맑은 고딕", 11, FontStyle.Bold);

            label2.Location = new Point(12, 50); label2.Size = new Size(280, 60);
            label2.ForeColor = Color.Cyan; label2.TextAlign = ContentAlignment.MiddleCenter;
            label2.Font = new Font("Consolas", 32, FontStyle.Bold);

            listBox1.Location = new Point(12, 120); listBox1.Size = new Size(280, 150);
            listBox1.BackColor = Color.FromArgb(40, 40, 40); listBox1.ForeColor = Color.Silver;
            listBox1.BorderStyle = BorderStyle.None;

            button4 = new Button { Text = "선택 항목 삭제", Location = new Point(12, 275), Size = new Size(280, 25), BackColor = Color.FromArgb(70, 70, 70), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            button4.Click += button4_Click; this.Controls.Add(button4);

            textBox1.Location = new Point(12, 315); textBox1.Size = new Size(180, 25);
            textBox1.BackColor = Color.FromArgb(50, 50, 50); textBox1.ForeColor = Color.White;

            button3.Location = new Point(200, 314); button3.Size = new Size(92, 26);
            button3.Text = "추가"; button3.BackColor = Color.DodgerBlue; button3.FlatStyle = FlatStyle.Flat; button3.ForeColor = Color.White;

            button1.Location = new Point(12, 420); button1.Size = new Size(280, 60);
            button1.Text = "집중 시작"; button1.BackColor = Color.ForestGreen; button1.FlatStyle = FlatStyle.Flat; button1.ForeColor = Color.White; button1.Font = new Font("맑은 고딕", 13, FontStyle.Bold);

            button2.Location = new Point(12, 495); button2.Size = new Size(280, 45);
            button2.Text = "해제 및 종료"; button2.BackColor = Color.Firebrick; button2.FlatStyle = FlatStyle.Flat; button2.ForeColor = Color.White;
        }

        private void CreateTimeSelectionUI()
        {
            Label lbl = new Label { Text = "집중 시간 (분):", Location = new Point(15, 355), ForeColor = Color.White, AutoSize = true };
            rdo30 = new RadioButton { Text = "30", Location = new Point(20, 380), ForeColor = Color.White, AutoSize = true };
            rdo60 = new RadioButton { Text = "60", Location = new Point(80, 380), ForeColor = Color.White, AutoSize = true };
            rdo90 = new RadioButton { Text = "90", Location = new Point(140, 380), ForeColor = Color.White, AutoSize = true };
            rdoInfinity = new RadioButton { Text = "무한", Location = new Point(200, 380), ForeColor = Color.White, Checked = true, AutoSize = true };
            this.Controls.AddRange(new Control[] { lbl, rdo30, rdo60, rdo90, rdoInfinity });
        }

        private bool CheckAdministrator() { using (WindowsIdentity id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
        private void button2_Click(object sender, EventArgs e) { UnblockWebsites(); Application.Exit(); }
        protected override void OnFormClosing(FormClosingEventArgs e) { UnblockWebsites(); base.OnFormClosing(e); }
    }
}