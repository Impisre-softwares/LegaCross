using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;

namespace LegaCross_Mobile
{
    public partial class Form1 : Form
    {
        private const int SCREEN_W = 240;
        private const int SCREEN_H = 320;

        private int[] screenBuffer = new int[SCREEN_W * SCREEN_H];

        private System.Windows.Forms.Timer gameTimer;
        private string appPath = "";

        [DllImport("coredll.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("coredll.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("coredll.dll")]
        static extern int SetDIBitsToDevice(IntPtr hdc, int xDest, int yDest, uint w, uint h, int xSrc, int ySrc, uint startScan, uint cLines, IntPtr lpvBits, ref BITMAPINFO lpbmi, uint colorUse);
        [DllImport("coredll.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
        private static extern bool PlaySound(string lpszName, IntPtr hModule, int dwFlags);

        const int DIB_RGB_COLORS = 0;
        const int SND_ASYNC = 0x0001;
        const int SND_LOOP = 0x0008;
        const int SND_FILENAME = 0x00020000;

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER { public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount; public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter; public uint biClrUsed; public uint biClrImportant; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; }

        private GCHandle screenBufferHandle;
        private IntPtr screenBufferPtr = IntPtr.Zero;
        private BITMAPINFO bmi;

        private class Texture
        {
            public int W;
            public int H;
            public int[] Pixels;
        }

        // Скомпилированный байт-код (.lccs)
        private List<string> scriptLines = new List<string>();
        private int scriptPointer = 0;

        // Текст и эффект печатной машинки
        private string fullDialog = "";
        private int visibleChars = 0;
        private string currentCharName = "";
        private bool isChoosing = false;
        private List<string> choiceTexts = new List<string>();
        private List<int> choiceTargets = new List<int>();

        // Игровое меню (MENU / MENUBG / ENDMENU)
        private bool isGameMenu = false;
        private string gameMenuTitle = "";
        private Texture menuBgTexture = null;

        // Состояние ресурсов (для сохранений)
        private string currentBgFile = "";
        private string currentCharFile = "none";
        private string currentMusicFile = "";

        // Переменные
        private Dictionary<string, object> variables = new Dictionary<string, object>();
        private Dictionary<string, Dictionary<int, object>> arrays = new Dictionary<string, Dictionary<int, object>>();
        private Stack<int> callStack = new Stack<int>();
        private bool isWaitingForClick = false;

        private Dictionary<string, Texture> imageCache = new Dictionary<string, Texture>();
        private Texture bgTexture = null;
        private Texture charTexture = null;

        // Меню и кнопки
        private bool isSettingsOpen = false;
        private string statusMessage = "";
        private int statusTimer = 0;

        private Rectangle btnSettingsIcon = new Rectangle(SCREEN_W - 25, 5, 20, 20);
        private Rectangle btnMenuResume = new Rectangle(50, 110, 140, 25);
        private Rectangle btnMenuSave = new Rectangle(50, 142, 140, 25);
        private Rectangle btnMenuLoad = new Rectangle(50, 174, 140, 25);
        private Rectangle btnMenuExit = new Rectangle(50, 206, 140, 25);

        public Form1()
        {
            this.Text = "LegaCross Mobile";
            this.ClientSize = new Size(SCREEN_W, SCREEN_H);
            this.MinimizeBox = false;
            this.WindowState = FormWindowState.Maximized;
            this.FormBorderStyle = FormBorderStyle.None;

            appPath = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().GetName().CodeBase);

            screenBufferHandle = GCHandle.Alloc(screenBuffer, GCHandleType.Pinned);
            screenBufferPtr = screenBufferHandle.AddrOfPinnedObject();

            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = SCREEN_W;
            bmi.bmiHeader.biHeight = -SCREEN_H;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;

            this.MouseDown += new MouseEventHandler(Form1_MouseDown);

            gameTimer = new System.Windows.Forms.Timer();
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
                SetDialog("SYSTEM", "ERROR: script.lccs not found!");
                return;
            }

            try
            {
                using (StreamReader sr = new StreamReader(scriptPath, Encoding.UTF8))
                {
                    string header = sr.ReadLine();
                    if (header != "LCMC1")
                    {
                        SetDialog("SYSTEM", "ERROR: Invalid .lccs format!");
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
                SetDialog("SYSTEM", "LOAD ERR: " + ex.Message);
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

        // --- ВИРТУАЛЬНАЯ МАШИНА (.LCCS RUNTIME) ---
        private void RunScript()
        {
            isWaitingForClick = false;
            int safety = 0;

            while (scriptPointer < scriptLines.Count)
            {
                if (++safety > 5000)
                {
                    SetDialog("SYSTEM", "ERROR: Infinite loop!");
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
                        bgTexture = LoadTexture(currentBgFile);
                        break;

                    case '&': // CHAR
                        currentCharFile = arg;
                        charTexture = (currentCharFile == "none") ? null : LoadTexture(currentCharFile);
                        break;

                    case '~': // MUSIC
                        currentMusicFile = arg;
                        string path = Path.Combine(appPath, currentMusicFile);
                        if (File.Exists(path)) PlaySound(path, IntPtr.Zero, SND_ASYNC | SND_LOOP | SND_FILENAME);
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
gameMenuTitle = ProcessText(arg);
menuBgTexture = null;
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
menuBgTexture = LoadTexture(mArg);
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
SetDialog("", "End of script. Tap to exit.");
}
// --- ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ ---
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
// --- СОХРАНЕНИЕ И ЗАГРУЗКА ---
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
menuBgTexture = null;
using (StreamReader sr = new StreamReader(savePath, Encoding.UTF8))
{
string line;
while ((line = sr.ReadLine()) != null)
{
if (line.StartsWith("PTR=")) scriptPointer = int.Parse(line.Substring(4));
else if (line.StartsWith("BG="))
{
currentBgFile = line.Substring(3);
bgTexture = string.IsNullOrEmpty(currentBgFile) ? null : LoadTexture(currentBgFile);
}
else if (line.StartsWith("CHAR="))
{
currentCharFile = line.Substring(5);
charTexture = (currentCharFile == "none" || string.IsNullOrEmpty(currentCharFile)) ? null : LoadTexture(currentCharFile);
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
// --- ОТРИСОВКА ---
private Rectangle GetChoiceRect(int index)
{
int btnW = isGameMenu ? 160 : (SCREEN_W - 40);
int btnX = (SCREEN_W - btnW) / 2;
int btnH = 25;
int gap = 6;
int totalH = choiceTexts.Count * btnH + (choiceTexts.Count - 1) * gap;
int startY = isGameMenu
? (SCREEN_H - totalH) / 2 + (!string.IsNullOrEmpty(gameMenuTitle) ? 14 : 0)
: 80;
return new Rectangle(btnX, startY + index * (btnH + gap), btnW, btnH);
}
private void GameLoop(object sender, EventArgs e)
{
for (int i = 0; i < screenBuffer.Length; i++) screenBuffer[i] = unchecked((int)0xFF000000);
Texture activeBg = (isGameMenu && menuBgTexture != null) ? menuBgTexture : bgTexture;
if (activeBg != null) DrawSpriteRaw(activeBg, 0, 0, false);
if (!isGameMenu && charTexture != null)
{
int cx = (SCREEN_W - charTexture.W) / 2;
int cy = SCREEN_H - charTexture.H - 60;
DrawSpriteRaw(charTexture, cx, cy, true);
}
if (visibleChars < fullDialog.Length)
visibleChars += 2;
if (visibleChars > fullDialog.Length)
visibleChars = fullDialog.Length;
if (isChoosing || isGameMenu)
{
if (isGameMenu && !string.IsNullOrEmpty(gameMenuTitle) && choiceTexts.Count > 0)
{
Rectangle firstBtn = GetChoiceRect(0);
int titleX = (SCREEN_W - gameMenuTitle.Length * 6) / 2;
int titleY = firstBtn.Y - 18;
DrawTextPixel(titleX + 1, titleY + 1, gameMenuTitle, unchecked((int)0xFF000000));
DrawTextPixel(titleX, titleY, gameMenuTitle, unchecked((int)0xFFFFFFFF));
}
for (int i = 0; i < choiceTexts.Count; i++)
{
Rectangle btnRect = GetChoiceRect(i);
DrawRectAlpha(btnRect.X, btnRect.Y, btnRect.Width, btnRect.Height, 0xCC000080);
DrawRectAlpha(btnRect.X, btnRect.Y, btnRect.Width, 1, 0xFFFFFFFF);
if (isGameMenu)
{
int textX = btnRect.X + (btnRect.Width - choiceTexts[i].Length * 6) / 2;
DrawTextPixel(textX, btnRect.Y + 9, choiceTexts[i], unchecked((int)0xFFFFFFFF));
}
else
{
DrawTextPixel(btnRect.X + 5, btnRect.Y + 8, choiceTexts[i], unchecked((int)0xFFFFFF00));
}
}
}
else
{
DrawRectAlpha(0, SCREEN_H - 80, SCREEN_W, 80, 0xCC000000);
DrawRectAlpha(0, SCREEN_H - 80, SCREEN_W, 2, 0xFFFFFFFF);
if (!string.IsNullOrEmpty(currentCharName))
DrawTextPixel(10, SCREEN_H - 75, currentCharName, unchecked((int)0xFFFFFF00));
if (!string.IsNullOrEmpty(fullDialog))
{
string textToDraw = fullDialog.Substring(0, visibleChars);
DrawTextWrapped(10, SCREEN_H - 60, textToDraw, unchecked((int)0xFFFFFFFF), SCREEN_W - 20);
}
if (visibleChars >= fullDialog.Length && isWaitingForClick)
DrawTextPixel(SCREEN_W - 15, SCREEN_H - 15, ">", unchecked((int)0xFFFFFF00));
}
if (!isSettingsOpen && !isGameMenu)
{
DrawRectAlpha(btnSettingsIcon.X, btnSettingsIcon.Y, btnSettingsIcon.Width, btnSettingsIcon.Height, 0xCC444444);
DrawRectAlpha(btnSettingsIcon.X, btnSettingsIcon.Y, btnSettingsIcon.Width, 2, 0xFFFFFFFF);
DrawTextPixel(btnSettingsIcon.X + 7, btnSettingsIcon.Y + 6, "M", unchecked((int)0xFFFFFFFF));
}
else if (isSettingsOpen)
{
DrawRectAlpha(0, 0, SCREEN_W, SCREEN_H, 0xAA000000);
DrawRectAlpha(30, 75, 180, 170, 0xFFC0C0C0);
DrawRectAlpha(30, 75, 180, 20, 0xFF000080);
DrawTextPixel(35, 81, "SYSTEM MENU", unchecked((int)0xFFFFFFFF));
DrawButton(btnMenuResume, "RESUME");
DrawButton(btnMenuSave, "SAVE GAME");
DrawButton(btnMenuLoad, "LOAD GAME");
DrawButton(btnMenuExit, "EXIT");
}
if (statusTimer > 0)
{
statusTimer--;
DrawRectAlpha(40, 10, 160, 20, 0xDD000000);
DrawTextPixel(50, 16, statusMessage, unchecked((int)0xFF00FF00));
}
IntPtr hdc = GetDC(this.Handle);
if (hdc != IntPtr.Zero)
{
SetDIBitsToDevice(hdc, 0, 0, (uint)SCREEN_W, (uint)SCREEN_H, 0, 0, 0, (uint)SCREEN_H, screenBufferPtr, ref bmi, DIB_RGB_COLORS);
ReleaseDC(this.Handle, hdc);
}
}
private void DrawButton(Rectangle rect, string text)
{
DrawRectAlpha(rect.X, rect.Y, rect.Width, rect.Height, 0xFF606060);
DrawRectAlpha(rect.X, rect.Y, rect.Width, 1, 0xFFFFFFFF);
int textX = rect.X + (rect.Width - text.Length * 6) / 2;
DrawTextPixel(textX, rect.Y + 9, text, unchecked((int)0xFFFFFFFF));
}
private void Form1_MouseDown(object sender, MouseEventArgs e)
{
Point p = new Point(e.X, e.Y);
if (isSettingsOpen)
{
if (btnMenuResume.Contains(p)) isSettingsOpen = false;
else if (btnMenuSave.Contains(p)) SaveState();
else if (btnMenuLoad.Contains(p)) LoadState();
else if (btnMenuExit.Contains(p)) this.Close();
return;
}
if (!isGameMenu && btnSettingsIcon.Contains(p)) { isSettingsOpen = true; return; }
if (isChoosing || isGameMenu)
{
for (int i = 0; i < choiceTexts.Count; i++)
{
if (GetChoiceRect(i).Contains(p))
{
scriptPointer = choiceTargets[i] + 1;
isChoosing = false;
isGameMenu = false;
menuBgTexture = null;
RunScript();
break;
}
}
}
else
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
}
private Texture LoadTexture(string filePath)
{
if (imageCache.ContainsKey(filePath)) return imageCache[filePath];
string path = Path.Combine(appPath, filePath);
if (!File.Exists(path)) return null;
try
{
using (Bitmap bmp = new Bitmap(path))
{
Texture tex = new Texture();
tex.W = bmp.Width;
tex.H = bmp.Height;
tex.Pixels = new int[tex.W * tex.H];
BitmapData data = bmp.LockBits(new Rectangle(0, 0, tex.W, tex.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
Marshal.Copy(data.Scan0, tex.Pixels, 0, tex.Pixels.Length);
bmp.UnlockBits(data);
imageCache[filePath] = tex;
return tex;
}
}
catch { return null; }
}
private void DrawSpriteRaw(Texture tex, int dx, int dy, bool transparent)
{
if (tex == null) return;
for (int y = 0; y < tex.H; y++)
{
int py = dy + y; if (py < 0 || py >= SCREEN_H) continue;
for (int x = 0; x < tex.W; x++)
{
int px = dx + x; if (px < 0 || px >= SCREEN_W) continue;
int color = tex.Pixels[x + y * tex.W];
if (transparent)
{
int r = (color >> 16) & 0xFF, g = (color >> 8) & 0xFF, b = color & 0xFF;
if (r > 200 && b > 200 && g < 30) continue;
}
screenBuffer[px + py * SCREEN_W] = color;
}
}
}
private void DrawRectAlpha(int x, int y, int w, int h, uint argb)
{
int alpha = (int)((argb >> 24) & 0xFF);
if (alpha == 0) return;
int srcR = (int)((argb >> 16) & 0xFF);
int srcG = (int)((argb >> 8) & 0xFF);
int srcB = (int)(argb & 0xFF);
int colorOpaque = unchecked((int)argb);
for (int py = y; py < y + h; py++)
{
if (py < 0 || py >= SCREEN_H) continue;
int rowOffset = py * SCREEN_W;
for (int px = x; px < x + w; px++)
{
if (px < 0 || px >= SCREEN_W) continue;
if (alpha == 255)
{
screenBuffer[rowOffset + px] = colorOpaque;
}
else
{
int dst = screenBuffer[rowOffset + px];
int dstR = (dst >> 16) & 0xFF;
int dstG = (dst >> 8) & 0xFF;
int dstB = dst & 0xFF;
int outR = ((srcR * alpha) + (dstR * (255 - alpha))) >> 8;
int outG = ((srcG * alpha) + (dstG * (255 - alpha))) >> 8;
int outB = ((srcB * alpha) + (dstB * (255 - alpha))) >> 8;
screenBuffer[rowOffset + px] = unchecked((int)0xFF000000) | (outR << 16) | (outG << 8) | outB;
}
}
}
}
private static readonly byte[] FONT_5x7 = new byte[]
{
0x00,0x00,0x00,0x00,0x00,0x00,0x00, // 0: Space
0x0E,0x11,0x13,0x15,0x19,0x11,0x0E, // 1: 0
0x04,0x0C,0x04,0x04,0x04,0x04,0x0E, // 2: 1
0x0E,0x11,0x01,0x02,0x04,0x08,0x1F, // 3: 2
0x1F,0x02,0x04,0x02,0x01,0x11,0x0E, // 4: 3
0x02,0x06,0x0A,0x12,0x1F,0x02,0x02, // 5: 4
0x1F,0x10,0x1E,0x01,0x01,0x11,0x0E, // 6: 5
0x06,0x08,0x10,0x1E,0x11,0x11,0x0E, // 7: 6
0x1F,0x01,0x02,0x04,0x08,0x08,0x08, // 8: 7
0x0E,0x11,0x11,0x0E,0x11,0x11,0x0E, // 9: 8
0x0E,0x11,0x11,0x0F,0x01,0x02,0x0C, // 10: 9
0x00,0x0C,0x0C,0x00,0x0C,0x0C,0x00, // 11: :
0x0E,0x11,0x11,0x1F,0x11,0x11,0x11, // 12: A
0x1E,0x11,0x11,0x1E,0x11,0x11,0x1E, // 13: B
0x0E,0x11,0x10,0x10,0x10,0x11,0x0E, // 14: C
0x1E,0x11,0x11,0x11,0x11,0x11,0x1E, // 15: D
0x1F,0x10,0x10,0x1E,0x10,0x10,0x1F, // 16: E
0x1F,0x10,0x10,0x1E,0x10,0x10,0x10, // 17: F
0x0E,0x11,0x10,0x17,0x11,0x11,0x0F, // 18: G
0x11,0x11,0x11,0x1F,0x11,0x11,0x11, // 19: H
0x0E,0x04,0x04,0x04,0x04,0x04,0x0E, // 20: I
0x07,0x02,0x02,0x02,0x02,0x12,0x0C, // 21: J
0x11,0x12,0x14,0x18,0x14,0x12,0x11, // 22: K
0x10,0x10,0x10,0x10,0x10,0x10,0x1F, // 23: L
0x11,0x1B,0x15,0x15,0x11,0x11,0x11, // 24: M
0x11,0x11,0x19,0x15,0x13,0x11,0x11, // 25: N
0x0E,0x11,0x11,0x11,0x11,0x11,0x0E, // 26: O
0x1E,0x11,0x11,0x1E,0x10,0x10,0x10, // 27: P
0x0E,0x11,0x11,0x11,0x15,0x12,0x0D, // 28: Q
0x1E,0x11,0x11,0x1E,0x14,0x12,0x11, // 29: R
0x0F,0x10,0x10,0x0E,0x01,0x01,0x1E, // 30: S
0x1F,0x04,0x04,0x04,0x04,0x04,0x04, // 31: T
0x11,0x11,0x11,0x11,0x11,0x11,0x0E, // 32: U
0x11,0x11,0x11,0x11,0x11,0x0A,0x04, // 33: V
0x11,0x11,0x11,0x15,0x15,0x1B,0x11, // 34: W
0x11,0x11,0x0A,0x04,0x0A,0x11,0x11, // 35: X
0x11,0x11,0x0A,0x04,0x04,0x04,0x04, // 36: Y
0x1F,0x01,0x02,0x04,0x08,0x10,0x1F, // 37: Z
0x00,0x00,0x00,0x00,0x00,0x06,0x06, // 38: .
0x04,0x04,0x04,0x04,0x04,0x00,0x04, // 39: !
0x0E,0x11,0x01,0x02,0x04,0x00,0x04, // 40: ?
0x00,0x00,0x00,0x00,0x06,0x04,0x08, // 41: ,
0x0C,0x04,0x08,0x00,0x00,0x00,0x00, // 42: '
0x00,0x00,0x00,0x1F,0x00,0x00,0x00, // 43: -
0x10,0x08,0x04,0x02,0x04,0x08,0x10, // 44: >
// Кириллица А-Я (45..76) + Ё (77)
0x0E,0x11,0x11,0x1F,0x11,0x11,0x11, // 45: А
0x1F,0x10,0x10,0x1E,0x11,0x11,0x1E, // 46: Б
0x1E,0x11,0x11,0x1E,0x11,0x11,0x1E, // 47: В
0x1F,0x10,0x10,0x10,0x10,0x10,0x10, // 48: Г
0x06,0x0A,0x0A,0x0A,0x0A,0x1F,0x11, // 49: Д
0x1F,0x10,0x10,0x1E,0x10,0x10,0x1F, // 50: Е
0x15,0x15,0x0E,0x04,0x0E,0x15,0x15, // 51: Ж
0x0E,0x11,0x01,0x06,0x01,0x11,0x0E, // 52: З
0x11,0x11,0x13,0x15,0x19,0x11,0x11, // 53: И
0x15,0x11,0x13,0x15,0x19,0x11,0x11, // 54: Й
0x11,0x12,0x14,0x18,0x14,0x12,0x11, // 55: К
0x07,0x09,0x09,0x09,0x09,0x09,0x11, // 56: Л
0x11,0x1B,0x15,0x15,0x11,0x11,0x11, // 57: М
0x11,0x11,0x11,0x1F,0x11,0x11,0x11, // 58: Н
0x0E,0x11,0x11,0x11,0x11,0x11,0x0E, // 59: О
0x1F,0x11,0x11,0x11,0x11,0x11,0x11, // 60: П
0x1E,0x11,0x11,0x1E,0x10,0x10,0x10, // 61: Р
0x0E,0x11,0x10,0x10,0x10,0x11,0x0E, // 62: С
0x1F,0x04,0x04,0x04,0x04,0x04,0x04, // 63: Т
0x11,0x11,0x11,0x0F,0x01,0x11,0x0E, // 64: У
0x04,0x0E,0x15,0x15,0x15,0x0E,0x04, // 65: Ф
0x11,0x11,0x0A,0x04,0x0A,0x11,0x11, // 66: Х
0x12,0x12,0x12,0x12,0x12,0x1F,0x01, // 67: Ц
0x11,0x11,0x11,0x0F,0x01,0x01,0x01, // 68: Ч
0x15,0x15,0x15,0x15,0x15,0x15,0x1F, // 69: Ш
0x15,0x15,0x15,0x15,0x15,0x1F,0x01, // 70: Щ
0x18,0x08,0x08,0x0E,0x09,0x09,0x0E, // 71: Ъ
0x11,0x11,0x11,0x19,0x15,0x15,0x19, // 72: Ы
0x10,0x10,0x10,0x1E,0x11,0x11,0x1E, // 73: Ь
0x0E,0x11,0x01,0x07,0x01,0x11,0x0E, // 74: Э
0x12,0x15,0x15,0x1D,0x15,0x15,0x12, // 75: Ю
0x0F,0x11,0x11,0x0F,0x05,0x09,0x11, // 76: Я
0x0A,0x1F,0x10,0x1E,0x10,0x10,0x1F  // 77: Ё
};
private void DrawTextPixel(int x, int y, string text, int color)
{
int cx = x;
char apostrophe = (char)39;
for (int i = 0; i < text.Length; i++)
{
char c = char.ToUpper(text[i]);
if (c == ' ') { cx += 6; continue; }
int idx = -1;
if (c >= '0' && c <= '9') idx = 1 + (c - '0');
else if (c == ':') idx = 11;
else if (c >= 'A' && c <= 'Z') idx = 12 + (c - 'A');
else if (c == '.') idx = 38;
else if (c == '!') idx = 39;
else if (c == '?') idx = 40;
else if (c == ',') idx = 41;
else if (c == apostrophe) idx = 42;
else if (c == '-') idx = 43;
else if (c == '>') idx = 44;
else if (c >= 'А' && c <= 'Я') idx = 45 + (c - 'А');
else if (c == 'Ё') idx = 77;
if (idx == -1) { cx += 6; continue; }
int baseIdx = idx * 7;
if (baseIdx >= 0 && baseIdx + 6 < FONT_5x7.Length)
{
for (int gy = 0; gy < 7; gy++)
{
byte row = FONT_5x7[baseIdx + gy];
for (int gx = 0; gx < 5; gx++)
{
if ((row & (1 << (4 - gx))) != 0)
{
int px = cx + gx;
int py = y + gy;
if (px >= 0 && px < SCREEN_W && py >= 0 && py < SCREEN_H)
screenBuffer[py * SCREEN_W + px] = color;
}
}
}
}
cx += 6;
}
}
private void DrawTextWrapped(int x, int y, string text, int color, int maxWidth)
{
string[] words = text.Split(' ');
int curX = x; int curY = y; int lineHeight = 10;
foreach (string word in words)
{
int wordWidth = word.Length * 6;
if (curX + wordWidth > x + maxWidth) { curX = x; curY += lineHeight; }
DrawTextPixel(curX, curY, word, color);
curX += wordWidth + 6;
}
}
protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
{
PlaySound(null, IntPtr.Zero, 0);
gameTimer.Enabled = false;
if (screenBufferHandle.IsAllocated) screenBufferHandle.Free();
base.OnClosing(e);
}
}
}
