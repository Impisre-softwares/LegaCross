using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;

namespace LegaCross_Windows
{
    public partial class Form1 : Form
    {
        private const int SCREEN_W = 640;
        private const int SCREEN_H = 480;

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool PlaySound(string lpszName, IntPtr hModule, int dwFlags);

        private const int SND_ASYNC = 0x0001;
        private const int SND_LOOP = 0x0008;
        private const int SND_FILENAME = 0x00020000;

        private Timer gameTimer;
        private string appPath = "";

        // Bytecode
        private List<string> scriptLines = new List<string>();
        private int scriptPointer = 0;

        // Dialog & Typewriter
        private string fullDialog = "";
        private int visibleChars = 0;
        private string currentCharName = "";
        private bool isChoosing = false;
        private List<string> choiceTexts = new List<string>();
        private List<int> choiceTargets = new List<int>();
        private int hoveredChoice = -1;

        // Game Menu (MENU / MENUBG / ENDMENU)
        private bool isGameMenu = false;
        private string gameMenuTitle = "";
        private Bitmap menuBgBitmap = null;

        // Assets
        private string currentBgFile = "";
        private string currentCharFile = "none";
        private string currentMusicFile = "";
        private Bitmap bgBitmap = null;
        private Bitmap charBitmap = null;
        private Dictionary<string, Bitmap> imageCache = new Dictionary<string, Bitmap>();

        // Variables & Call stack
        private Dictionary<string, object> variables = new Dictionary<string, object>();
        private Dictionary<string, Dictionary<int, object>> arrays = new Dictionary<string, Dictionary<int, object>>();
        private Stack<int> callStack = new Stack<int>();
        private bool isWaitingForClick = false;

        // UI & Menu
        private bool isSettingsOpen = false;
        private string statusMessage = "";
        private int statusTimer = 0;

        private Rectangle btnSettingsIcon = new Rectangle(SCREEN_W - 75, 10, 65, 26);
        private Rectangle btnMenuResume = new Rectangle(220, 165, 200, 36);
        private Rectangle btnMenuSave = new Rectangle(220, 210, 200, 36);
        private Rectangle btnMenuLoad = new Rectangle(220, 255, 200, 36);
        private Rectangle btnMenuExit = new Rectangle(220, 300, 200, 36);

        private Font fontName = new Font("Tahoma", 13F, FontStyle.Bold);
        private Font fontDialog = new Font("Tahoma", 12F, FontStyle.Regular);
        private Font fontChoice = new Font("Tahoma", 11F, FontStyle.Bold);
        private Font fontUi = new Font("Tahoma", 10F, FontStyle.Bold);
        private Font fontMenuTitle = new Font("Tahoma", 20F, FontStyle.Bold);

        public Form1()
        {
            this.Text = "LegaCross Engine (Windows)";
            this.ClientSize = new Size(SCREEN_W, SCREEN_H);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.DoubleBuffered = true;

            appPath = Application.StartupPath;

            this.MouseDown += new MouseEventHandler(Form1_MouseDown);
            this.MouseMove += new MouseEventHandler(Form1_MouseMove);
            this.KeyDown += new KeyEventHandler(Form1_KeyDown);

            gameTimer = new Timer();
            gameTimer.Interval = 33;
            gameTimer.Tick += new EventHandler(GameLoop);
            gameTimer.Enabled = true;

            LoadGame();
        }

        private void LoadGame()
        {
            scriptLines.Clear();
            string scriptPath = Path.Combine(appPath, "script.lccs");

            if (!File.Exists(scriptPath))
            {
                SetDialog("SYSTEM", "ERROR: script.lccs not found in application folder!");
                return;
            }

            try
            {
                using (StreamReader sr = new StreamReader(scriptPath, Encoding.UTF8))
                {
                    string header = sr.ReadLine();
                    if (header != "LCMC1")
                    {
                        SetDialog("SYSTEM", "ERROR: Invalid .lccs file signature!");
                        return;
                    }

                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length > 0)
                            scriptLines.Add(line);
                    }
                }
            }
            catch (Exception ex)
            {
                SetDialog("SYSTEM", "LOAD ERROR: " + ex.Message);
                return;
            }

            if (scriptLines.Count > 0 && scriptLines[0][0] == 'M')
                scriptPointer = 1;

            RunScript();
        }

        private void SetDialog(string charName, string text)
        {
            currentCharName = charName;
            fullDialog = text;
            visibleChars = 0;
        }

        private void RunScript()
        {
            isWaitingForClick = false;
            int safety = 0;

            while (scriptPointer < scriptLines.Count)
            {
                if (++safety > 5000)
                {
                    SetDialog("SYSTEM", "ERROR: Infinite loop detected!");
                    return;
                }

                string cmd = scriptLines[scriptPointer];
                scriptPointer++;

                char op = cmd[0];
                string arg = cmd.Length > 1 ? cmd.Substring(1) : "";

                switch (op)
                {
                    case '^': // BG
                        currentBgFile = arg;
                        bgBitmap = LoadImage(currentBgFile, false);
                        break;

                    case '&': // CHAR
                        currentCharFile = arg;
                        charBitmap = (currentCharFile == "none") ? null : LoadImage(currentCharFile, true);
                        break;

                    case '~': // MUSIC
                        currentMusicFile = arg;
                        string mPath = Path.Combine(appPath, currentMusicFile);
                        if (File.Exists(mPath))
                            PlaySound(mPath, IntPtr.Zero, SND_ASYNC | SND_LOOP | SND_FILENAME);
                        break;

                    case '_': // STOPMUSIC
                        currentMusicFile = "";
                        PlaySound(null, IntPtr.Zero, 0);
                        break;

                    case '$': // SET
                        string[] setParts = arg.Split('=');
                        if (setParts.Length == 2)
                        {
                            string varName = setParts[0].Trim();
                            object value = ParseValue(setParts[1].Trim());

                            if (varName.IndexOf('[') >= 0)
                            {
                                int idx1 = varName.IndexOf('[');
                                int idx2 = varName.IndexOf(']');
                                string arrName = varName.Substring(0, idx1);
                                int idx = int.Parse(varName.Substring(idx1 + 1, idx2 - idx1 - 1));
                                if (!arrays.ContainsKey(arrName)) arrays[arrName] = new Dictionary<int, object>();
                                arrays[arrName][idx] = value;
                            }
                            else variables[varName] = value;
                        }
                        break;

                    case '+': // ADD
                        string[] addParts = arg.Split('=');
                        if (addParts.Length == 2)
                        {
                            string varName = addParts[0].Trim();
                            int val = int.Parse(addParts[1].Trim());
                            if (!variables.ContainsKey(varName) || !(variables[varName] is int)) variables[varName] = 0;
                            variables[varName] = (int)variables[varName] + val;
                        }
                        break;

                    case '%': // IF
                        if (!EvaluateCondition(arg))
                        {
                            int depth = 1;
                            while (scriptPointer < scriptLines.Count && depth > 0)
                            {
                                char c = scriptLines[scriptPointer][0];
                                if (c == '%') depth++;
                                else if (c == ';') depth--;
                                else if (c == ':' && depth == 1) { scriptPointer++; break; }
                                scriptPointer++;
                            }
                        }
                        break;

                    case ':': // ELSE
                        {
                            int depth = 1;
                            while (scriptPointer < scriptLines.Count && depth > 0)
                            {
                                char c = scriptLines[scriptPointer][0];
                                if (c == '%') depth++;
                                else if (c == ';') depth--;
                                scriptPointer++;
                            }
                        }
                        break;

                    case ';': // ENDIF
                    case '!': // LABEL
                        break;

                    case '*': // WHILE
                        if (!EvaluateCondition(arg))
                        {
                            int depth = 1;
                            while (scriptPointer < scriptLines.Count && depth > 0)
                            {
                                char c = scriptLines[scriptPointer][0];
                                if (c == '*') depth++;
                                else if (c == '/') depth--;
                                scriptPointer++;
                            }
                        }
                        break;
                    case '/': // ENDWHILE
                        {
                            int depth = 1;
                            scriptPointer -= 2;
                            while (scriptPointer >= 0 && depth > 0)
                            {
                                char c = scriptLines[scriptPointer][0];
                                if (c == '/') depth++;
                                else if (c == '*') depth--;
                                if (depth > 0) scriptPointer--;
                            }
                        }
                        break;
                    case '(': // FUNC
                        {
                            int depth = 1;
                            while (scriptPointer < scriptLines.Count && depth > 0)
                            {
                                char c = scriptLines[scriptPointer][0];
                                if (c == '(') depth++;
                                else if (c == '=') depth--;
                                scriptPointer++;
                            }
                        }
                        break;
                    case ')': // CALL
                        callStack.Push(scriptPointer);
                        scriptPointer = int.Parse(arg) + 1;
                        break;
                    case '=': // RETURN
                        if (callStack.Count > 0) scriptPointer = callStack.Pop();
                        break;
                    case '?': // CHOICE
                        isChoosing = true;
                        isGameMenu = false;
                        hoveredChoice = -1;
                        SetDialog("", "");
                        choiceTexts.Clear();
                        choiceTargets.Clear();
                        while (scriptPointer < scriptLines.Count && scriptLines[scriptPointer][0] == '-')
                        {
                            string choiceData = scriptLines[scriptPointer].Substring(1);
                            int pipeIdx = choiceData.LastIndexOf('|');
                            if (pipeIdx > 0)
                            {
                                choiceTexts.Add(ProcessText(choiceData.Substring(0, pipeIdx)));
                                choiceTargets.Add(int.Parse(choiceData.Substring(pipeIdx + 1)));
                            }
                            scriptPointer++;
                        }
                        return;
                    case '[': // MENU
                        isGameMenu = true;
                        isChoosing = false;
                        hoveredChoice = -1;
                        gameMenuTitle = ProcessText(arg);
                        menuBgBitmap = null;
                        SetDialog("", "");
                        choiceTexts.Clear();
                        choiceTargets.Clear();
                        while (scriptPointer < scriptLines.Count)
                        {
                            string mLine = scriptLines[scriptPointer];
                            char mOp = mLine[0];
                            string mArg = mLine.Length > 1 ? mLine.Substring(1) : "";
                            scriptPointer++;
                            if (mOp == ']') // MENUBG
                            {
                                menuBgBitmap = LoadImage(mArg, false);
                            }
                            else if (mOp == '-') // Пункт меню
                            {
                                int pipeIdx = mArg.LastIndexOf('|');
                                if (pipeIdx > 0)
                                {
                                    choiceTexts.Add(ProcessText(mArg.Substring(0, pipeIdx)));
                                    choiceTargets.Add(int.Parse(mArg.Substring(pipeIdx + 1)));
                                }
                            }
                            else if (mOp == '}') // ENDMENU
                            {
                                break;
                            }
                        }
                        return;
                    case '>': // GOTO
                        scriptPointer = int.Parse(arg) + 1;
                        break;
                    case '@': // SAY
                        string text = ProcessText(arg);
                        int colonIdx = text.IndexOf(": ");
                        if (colonIdx > 0)
                            SetDialog(text.Substring(0, colonIdx), text.Substring(colonIdx + 2));
                        else
                            SetDialog("", text);
                        isWaitingForClick = true;
                        return;
                    case '.': // WAIT
                        SetDialog("", "");
                        isWaitingForClick = true;
                        return;
                }
            }
            SetDialog("", "End of script. Click or press SPACE to exit.");
        }
        private object ParseValue(string str)
        {
            char quote = (char)34;
            if (str.Length >= 2 && str[0] == quote && str[str.Length - 1] == quote)
                return str.Substring(1, str.Length - 2);
            try { return int.Parse(str); }
            catch
            {
                if (variables.ContainsKey(str)) return variables[str];
                return str;
            }
        }
        private bool EvaluateCondition(string cond)
        {
            List<string> ops = new List<string>();
            ops.Add(">=");
            ops.Add("<=");
            ops.Add("==");
            ops.Add("!=");
            ops.Add(">");
            ops.Add("<");
            foreach (string op in ops)
            {
                int idx = cond.IndexOf(op);
                if (idx > 0)
                {
                    string leftStr = cond.Substring(0, idx).Trim();
                    string rightStr = cond.Substring(idx + op.Length).Trim();
                    object leftVal = variables.ContainsKey(leftStr) ? variables[leftStr] : ParseValue(leftStr);
                    object rightVal = ParseValue(rightStr);
                    if (leftVal is int && rightVal is int)
                    {
                        int a = (int)leftVal;
                        int b = (int)rightVal;
                        if (op == ">=") return a >= b;
                        if (op == "<=") return a <= b;
                        if (op == "==") return a == b;
                        if (op == "!=") return a != b;
                        if (op == ">") return a > b;
                        if (op == "<") return a < b;
                    }
                    else
                    {
                        string a = leftVal != null ? leftVal.ToString() : "";
                        string b = rightVal != null ? rightVal.ToString() : "";
                        if (op == "==") return a == b;
                        if (op == "!=") return a != b;
                    }
                }
            }
            return false;
        }
        private string ProcessText(string text)
        {
            foreach (KeyValuePair<string, object> v in variables)
                text = text.Replace("{" + v.Key + "}", v.Value.ToString());
            foreach (KeyValuePair<string, Dictionary<int, object>> arr in arrays)
            {
                foreach (KeyValuePair<int, object> item in arr.Value)
                    text = text.Replace("{" + arr.Key + "[" + item.Key + "]}", item.Value.ToString());
            }
            return text;
        }
        // --- SAVE & LOAD ---
        private void SaveState()
        {
            try
            {
                string savePath = Path.Combine(appPath, "save.dat");
                using (StreamWriter sw = new StreamWriter(savePath, false, Encoding.UTF8))
                {
                    sw.WriteLine("PTR=" + scriptPointer);
                    sw.WriteLine("BG=" + currentBgFile);
                    sw.WriteLine("CHAR=" + currentCharFile);
                    sw.WriteLine("MUSIC=" + currentMusicFile);
                    foreach (KeyValuePair<string, object> v in variables)
                    {
                        string type = (v.Value is int) ? "I" : "S";
                        sw.WriteLine("VAR=" + type + ":" + v.Key + "=" + v.Value.ToString());
                    }
                }
                ShowStatus("GAME SAVED!");
            }
            catch { ShowStatus("SAVE ERROR!"); }
        }
        private void LoadState()
        {
            try
            {
                string savePath = Path.Combine(appPath, "save.dat");
                if (!File.Exists(savePath)) { ShowStatus("NO SAVE FOUND!"); return; }
                variables.Clear();
                arrays.Clear();
                callStack.Clear();
                isChoosing = false;
                isGameMenu = false;
                menuBgBitmap = null;
                using (StreamReader sr = new StreamReader(savePath, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.StartsWith("PTR=")) scriptPointer = int.Parse(line.Substring(4));
                        else if (line.StartsWith("BG="))
                        {
                            currentBgFile = line.Substring(3);
                            bgBitmap = string.IsNullOrEmpty(currentBgFile) ? null : LoadImage(currentBgFile, false);
                        }
                        else if (line.StartsWith("CHAR="))
                        {
                            currentCharFile = line.Substring(5);
                            charBitmap = (currentCharFile == "none" || string.IsNullOrEmpty(currentCharFile)) ? null : LoadImage(currentCharFile, true);
                        }
                        else if (line.StartsWith("MUSIC="))
                        {
                            currentMusicFile = line.Substring(6);
                            PlaySound(null, IntPtr.Zero, 0);
                            if (!string.IsNullOrEmpty(currentMusicFile))
                            {
                                string mPath = Path.Combine(appPath, currentMusicFile);
                                if (File.Exists(mPath)) PlaySound(mPath, IntPtr.Zero, SND_ASYNC | SND_LOOP | SND_FILENAME);
                            }
                        }
                        else if (line.StartsWith("VAR="))
                        {
                            string data = line.Substring(4);
                            string type = data.Substring(0, 1);
                            string rest = data.Substring(2);
                            int eqIdx = rest.IndexOf('=');
                            string key = rest.Substring(0, eqIdx);
                            string val = rest.Substring(eqIdx + 1);
                            variables[key] = (type == "I") ? (object)int.Parse(val) : val;
                        }
                    }
                }
                isSettingsOpen = false;
                if (scriptPointer > 0) scriptPointer--;
                RunScript();
                ShowStatus("GAME LOADED!");
            }
            catch { ShowStatus("LOAD ERROR!"); }
        }
        private void ShowStatus(string msg)
        {
            statusMessage = msg;
            statusTimer = 60;
        }
        private Bitmap LoadImage(string filePath, bool chromaKey)
        {
            string cacheKey = filePath + (chromaKey ? "_t" : "_o");
            if (imageCache.ContainsKey(cacheKey)) return imageCache[cacheKey];
            string path = Path.Combine(appPath, filePath);
            if (!File.Exists(path)) return null;
            try
            {
                Bitmap raw = new Bitmap(path);
                Bitmap bmp = new Bitmap(raw.Width, raw.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                }
                raw.Dispose();
                if (chromaKey)
                {
                    // Remove magenta background (R > 200, B > 200, G < 30)
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.R > 200 && c.B > 200 && c.G < 30)
                                bmp.SetPixel(x, y, Color.Transparent);
                        }
                    }
                }
                imageCache[cacheKey] = bmp;
                return bmp;
            }
            catch { return null; }
        }
        // --- RENDERING ---
        private void GameLoop(object sender, EventArgs e)
        {
            if (visibleChars < fullDialog.Length)
            {
                visibleChars += 2;
                if (visibleChars > fullDialog.Length) visibleChars = fullDialog.Length;
            }
            if (statusTimer > 0) statusTimer--;
            this.Invalidate();
        }
        private Rectangle GetChoiceRect(int index)
        {
            int btnW = isGameMenu ? 320 : (SCREEN_W - 160);
            int btnX = (SCREEN_W - btnW) / 2;
            int btnH = 38;
            int gap = 10;
            int totalH = choiceTexts.Count * btnH + (choiceTexts.Count - 1) * gap;
            int startY = (SCREEN_H - totalH) / 2 + (isGameMenu && !string.IsNullOrEmpty(gameMenuTitle) ? 25 : 0);
            return new Rectangle(btnX, startY + index * (btnH + gap), btnW, btnH);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.Clear(Color.Black);
            // Background (stretched to 640x480)
            Bitmap activeBg = (isGameMenu && menuBgBitmap != null) ? menuBgBitmap : bgBitmap;
            if (activeBg != null)
            {
                g.DrawImage(activeBg, 0, 0, SCREEN_W, SCREEN_H);
            }
            // Character sprite (scaled 1.5x if small mobile sprite, centered, hidden during MENU)
            int dialogH = 130;
            if (!isGameMenu && charBitmap != null)
            {
                int cw = charBitmap.Width < 200 ? (int)(charBitmap.Width * 1.5) : charBitmap.Width;
                int ch = charBitmap.Height < 250 ? (int)(charBitmap.Height * 1.5) : charBitmap.Height;
                int cx = (SCREEN_W - cw) / 2;
                int cy = SCREEN_H - dialogH - ch + 20;
                g.DrawImage(charBitmap, cx, cy, cw, ch);
            }
            if (isChoosing || isGameMenu)
            {
                if (isGameMenu && !string.IsNullOrEmpty(gameMenuTitle) && choiceTexts.Count > 0)
                {
                    Rectangle firstBtn = GetChoiceRect(0);
                    SizeF titleSz = g.MeasureString(gameMenuTitle, fontMenuTitle);
                    float titleX = (SCREEN_W - titleSz.Width) / 2;
                    float titleY = firstBtn.Y - titleSz.Height - 24;
                    g.DrawString(gameMenuTitle, fontMenuTitle, Brushes.Black, titleX + 2, titleY + 2);
                    g.DrawString(gameMenuTitle, fontMenuTitle, Brushes.White, titleX, titleY);
                }
                for (int i = 0; i < choiceTexts.Count; i++)
                {
                    Rectangle btnRect = GetChoiceRect(i);
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(210, i == hoveredChoice ? 0 : 10, i == hoveredChoice ? 90 : 20, i == hoveredChoice ? 180 : 100)))
                    {
                        g.FillRectangle(br, btnRect);
                    }
                    g.DrawRectangle(i == hoveredChoice ? Pens.Yellow : Pens.White, btnRect);
                    if (isGameMenu)
                    {
                        SizeF txtSz = g.MeasureString(choiceTexts[i], fontChoice);
                        g.DrawString(choiceTexts[i], fontChoice, i == hoveredChoice ? Brushes.Yellow : Brushes.White,
                        btnRect.X + (btnRect.Width - txtSz.Width) / 2,
                        btnRect.Y + (btnRect.Height - txtSz.Height) / 2);
                    }
                    else
                    {
                        g.DrawString(choiceTexts[i], fontChoice, Brushes.Yellow, btnRect.X + 14, btnRect.Y + 9);
                    }
                }
            }
            else
            {
                // Semi-transparent dialog box
                Rectangle boxRect = new Rectangle(0, SCREEN_H - dialogH, SCREEN_W, dialogH);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(205, 0, 0, 0)))
                {
                    g.FillRectangle(br, boxRect);
                }
                g.DrawLine(new Pen(Color.White, 2), 0, SCREEN_H - dialogH, SCREEN_W, SCREEN_H - dialogH);
                if (!string.IsNullOrEmpty(currentCharName))
                {
                    g.DrawString(currentCharName, fontName, Brushes.Yellow, 20, SCREEN_H - dialogH + 10);
                }
                if (!string.IsNullOrEmpty(fullDialog))
                {
                    string visibleText = fullDialog.Substring(0, visibleChars);
                    RectangleF textArea = new RectangleF(20, SCREEN_H - dialogH + 38, SCREEN_W - 40, dialogH - 48);
                    g.DrawString(visibleText, fontDialog, Brushes.White, textArea);
                }
                if (visibleChars >= fullDialog.Length && isWaitingForClick)
                {
                    g.DrawString(">>", fontChoice, Brushes.Yellow, SCREEN_W - 35, SCREEN_H - 28);
                }
            }
            // System Menu Button
            if (!isSettingsOpen && !isGameMenu)
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(180, 50, 50, 50)))
                    g.FillRectangle(br, btnSettingsIcon);
                g.DrawRectangle(Pens.White, btnSettingsIcon);
                g.DrawString("MENU", fontUi, Brushes.White, btnSettingsIcon.X + 10, btnSettingsIcon.Y + 5);
            }
            else if (isSettingsOpen)
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                    g.FillRectangle(dim, 0, 0, SCREEN_W, SCREEN_H);
                Rectangle winRect = new Rectangle(190, 120, 260, 240);
                g.FillRectangle(Brushes.Silver, winRect);
                g.DrawRectangle(Pens.White, winRect);
                g.FillRectangle(Brushes.Navy, 190, 120, 260, 28);
                g.DrawString("SYSTEM MENU", fontUi, Brushes.White, 200, 126);
                DrawMenuButton(g, btnMenuResume, "RESUME");
                DrawMenuButton(g, btnMenuSave, "SAVE GAME");
                DrawMenuButton(g, btnMenuLoad, "LOAD GAME");
                DrawMenuButton(g, btnMenuExit, "EXIT");
            }
            if (statusTimer > 0)
            {
                Rectangle stRect = new Rectangle(220, 15, 200, 28);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
                    g.FillRectangle(br, stRect);
                g.DrawRectangle(Pens.Lime, stRect);
                g.DrawString(statusMessage, fontUi, Brushes.Lime, stRect.X + 45, stRect.Y + 6);
            }
        }
        private void DrawMenuButton(Graphics g, Rectangle rect, string text)
        {
            g.FillRectangle(Brushes.DimGray, rect);
            g.DrawRectangle(Pens.White, rect);
            SizeF sz = g.MeasureString(text, fontUi);
            g.DrawString(text, fontUi, Brushes.White, rect.X + (rect.Width - sz.Width) / 2, rect.Y + (rect.Height - sz.Height) / 2);
        }
        // --- INPUT ---
        private void Form1_MouseMove(object sender, MouseEventArgs e)
        {
            if (!isChoosing && !isGameMenu) return;
            hoveredChoice = -1;
            for (int i = 0; i < choiceTexts.Count; i++)
            {
                if (GetChoiceRect(i).Contains(e.Location))
                {
                    hoveredChoice = i;
                    break;
                }
            }
        }
        private void Form1_MouseDown(object sender, MouseEventArgs e)
        {
            if (isSettingsOpen)
            {
                if (btnMenuResume.Contains(e.Location)) isSettingsOpen = false;
                else if (btnMenuSave.Contains(e.Location)) SaveState();
                else if (btnMenuLoad.Contains(e.Location)) LoadState();
                else if (btnMenuExit.Contains(e.Location)) this.Close();
                return;
            }
            if (!isGameMenu && btnSettingsIcon.Contains(e.Location))
            {
                isSettingsOpen = true;
                return;
            }
            if (isChoosing || isGameMenu)
            {
                for (int i = 0; i < choiceTexts.Count; i++)
                {
                    if (GetChoiceRect(i).Contains(e.Location))
                    {
                        scriptPointer = choiceTargets[i] + 1;
                        isChoosing = false;
                        isGameMenu = false;
                        menuBgBitmap = null;
                        RunScript();
                        break;
                    }
                }
            }
            else
            {
                AdvanceDialog();
            }
        }
        private void Form1_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && !isGameMenu)
            {
                isSettingsOpen = !isSettingsOpen;
                return;
            }
            if (!isSettingsOpen && !isChoosing && !isGameMenu && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                AdvanceDialog();
            }
        }
        private void AdvanceDialog()
        {
            if (visibleChars < fullDialog.Length)
            {
                visibleChars = fullDialog.Length;
                return;
            }
            if (isWaitingForClick)
            {
                isWaitingForClick = false;
                RunScript();
            }
            else if (scriptPointer >= scriptLines.Count && fullDialog.IndexOf("End of script") >= 0)
            {
                this.Close();
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            PlaySound(null, IntPtr.Zero, 0);
            gameTimer.Enabled = false;
            base.OnFormClosing(e);
        }
    }
}
