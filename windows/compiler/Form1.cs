using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Text;

namespace LegaCross_WinCompiler
{
    public partial class Form1 : Form
    {
        private Button btnCompileDefault;
        private Button btnBrowse;
        private TextBox txtLog;
        private string appPath = "";

        public Form1()
        {
            this.Text = "LegaCross Windows Compiler (.NET 2.0)";
            this.ClientSize = new Size(460, 340);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(32, 32, 36);
            this.AllowDrop = true;

            this.DragEnter += new DragEventHandler(Form1_DragEnter);
            this.DragDrop += new DragEventHandler(Form1_DragDrop);

            appPath = Application.StartupPath;

            Label lblTitle = new Label();
            lblTitle.Text = "LegaCross Script Compiler (.lcc -> .lccs) | Drag & Drop supported";
            lblTitle.ForeColor = Color.White;
            lblTitle.BackColor = Color.FromArgb(0, 90, 180);
            lblTitle.TextAlign = ContentAlignment.MiddleCenter;
            lblTitle.Location = new Point(0, 0);
            lblTitle.Size = new Size(460, 28);
            lblTitle.Font = new Font("Tahoma", 9F, FontStyle.Bold);
            this.Controls.Add(lblTitle);

            btnCompileDefault = new Button();
            btnCompileDefault.Text = "Compile script.lcc (Current Folder)";
            btnCompileDefault.BackColor = Color.FromArgb(60, 60, 65);
            btnCompileDefault.ForeColor = Color.White;
            btnCompileDefault.FlatStyle = FlatStyle.Flat;
            btnCompileDefault.Location = new Point(12, 38);
            btnCompileDefault.Size = new Size(212, 34);
            btnCompileDefault.Click += new EventHandler(BtnCompileDefault_Click);
            this.Controls.Add(btnCompileDefault);

            btnBrowse = new Button();
            btnBrowse.Text = "Select .lcc file...";
            btnBrowse.BackColor = Color.FromArgb(60, 60, 65);
            btnBrowse.ForeColor = Color.White;
            btnBrowse.FlatStyle = FlatStyle.Flat;
            btnBrowse.Location = new Point(236, 38);
            btnBrowse.Size = new Size(212, 34);
            btnBrowse.Click += new EventHandler(BtnBrowse_Click);
            this.Controls.Add(btnBrowse);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.Black;
            txtLog.ForeColor = Color.Lime;
            txtLog.Font = new Font("Consolas", 9.5F);
            txtLog.Location = new Point(12, 82);
            txtLog.Size = new Size(436, 246);
            this.Controls.Add(txtLog);

            Log("Ready. Drop a .lcc file here or click a button above.");
            Log("Working directory: " + appPath);
        }

        private void Form1_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void Form1_DragDrop(object sender, DragEventArgs e)
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                RunCompilation(files[0]);
            }
        }

        private void Log(string msg)
        {
            txtLog.AppendText(msg + Environment.NewLine);
        }

        private void BtnCompileDefault_Click(object sender, EventArgs e)
        {
            RunCompilation(Path.Combine(appPath, "script.lcc"));
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "LegaCross Script (*.lcc)|*.lcc|All files (*.*)|*.*";
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                RunCompilation(ofd.FileName);
            }
        }

        private void RunCompilation(string inputFile)
        {
            txtLog.Clear();
            Log("Checking: " + inputFile);

            if (!File.Exists(inputFile))
            {
                Log("ERROR: File not found!");
                return;
            }

            string outputFile = Path.ChangeExtension(inputFile, ".lccs");

            try
            {
                Compile(inputFile, outputFile);
                Log("----------------------------------------");
                Log("SUCCESS! Output saved to:");
                Log(outputFile);
            }
            catch (Exception ex)
            {
                Log("----------------------------------------");
                Log("COMPILATION ERROR: " + ex.Message);
            }
        }

        private void Compile(string inputPath, string outputPath)
        {
            List<string> rawLines = new List<string>();
            Dictionary<string, int> labels = new Dictionary<string, int>();
            Dictionary<string, int> funcs = new Dictionary<string, int>();

            // Pass 1: Strip comments & index labels/functions
            using (StreamReader sr = new StreamReader(inputPath, Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                        continue;

                    int currentIndex = rawLines.Count;

                    if (trimmed.StartsWith("LABEL "))
                    {
                        string labelName = trimmed.Substring(6).Trim();
                        if (labels.ContainsKey(labelName))
                            throw new Exception("Duplicate LABEL: " + labelName);
                        labels[labelName] = currentIndex;
                        rawLines.Add("!");
                    }
                    else if (trimmed.StartsWith("FUNC "))
                    {
                        string funcName = trimmed.Substring(5).Trim();
                        if (funcs.ContainsKey(funcName))
                            throw new Exception("Duplicate FUNC: " + funcName);
                        funcs[funcName] = currentIndex;
                        rawLines.Add("(");
                    }
                    else
                    {
                        rawLines.Add(trimmed);
                    }
                }
            }

            // Pass 2: Tokenize to single-char opcodes
            List<string> compiledLines = new List<string>();
            bool inMenu = false;
            int menuItemsCount = 0;

            for (int i = 0; i < rawLines.Count; i++)
            {
                string cmd = rawLines[i];

                if (cmd == "!" || cmd == "(") compiledLines.Add(cmd);
                else if (cmd.StartsWith("MODE ")) compiledLines.Add("M" + cmd.Substring(5).Trim());
                else if (cmd.StartsWith("BG ")) compiledLines.Add("^" + cmd.Substring(3).Trim());
                else if (cmd.StartsWith("CHAR ")) compiledLines.Add("&" + cmd.Substring(5).Trim());
                else if (cmd.StartsWith("MUSIC ")) compiledLines.Add("~" + cmd.Substring(6).Trim());
                else if (cmd == "STOPMUSIC") compiledLines.Add("_");
                else if (cmd.StartsWith("SET ")) compiledLines.Add("$" + cmd.Substring(4).Trim());
                else if (cmd.StartsWith("ADD ")) compiledLines.Add("+" + cmd.Substring(4).Trim());
                else if (cmd.StartsWith("IF ")) compiledLines.Add("%" + cmd.Substring(3).Trim());
                else if (cmd == "ELSE") compiledLines.Add(":");
                else if (cmd == "ENDIF") compiledLines.Add(";");
                else if (cmd.StartsWith("WHILE ")) compiledLines.Add("*" + cmd.Substring(6).Trim());
                else if (cmd == "ENDWHILE") compiledLines.Add("/");
                else if (cmd.StartsWith("CALL "))
                {
                    string funcName = cmd.Substring(5).Trim();
                    if (!funcs.ContainsKey(funcName))
                        throw new Exception("Unknown FUNC: " + funcName);
                    compiledLines.Add(")" + funcs[funcName]);
                }
                else if (cmd == "RETURN") compiledLines.Add("=");
                else if (cmd == "CHOICE") compiledLines.Add("?");
                else if (cmd == "MENU" || cmd.StartsWith("MENU "))
                {
                    if (inMenu)
                        throw new Exception("Nested MENU is not allowed. Close previous MENU with ENDMENU.");
                    inMenu = true;
                    menuItemsCount = 0;
                    string menuTitle = cmd.Length > 4 ? cmd.Substring(5).Trim() : "";
                    compiledLines.Add("[" + menuTitle);
                }
                else if (cmd.StartsWith("MENUBG "))
                {
                    if (!inMenu)
                        throw new Exception("MENUBG can only be used inside a MENU block.");
                    compiledLines.Add("]" + cmd.Substring(7).Trim());
                }
                else if (cmd == "ENDMENU")
                {
                    if (!inMenu)
                        throw new Exception("ENDMENU without matching MENU.");
                    if (menuItemsCount == 0)
                        throw new Exception("MENU must contain at least one option (- Text -> LABEL).");
                    inMenu = false;
                    compiledLines.Add("}");
                }
                else if (cmd.StartsWith("- "))
                {
                    string choiceLine = cmd.Substring(2);
int arrowIndex = choiceLine.IndexOf("->");
if (arrowIndex > 0)
{
string textPart = choiceLine.Substring(0, arrowIndex).Trim();
string labelPart = choiceLine.Substring(arrowIndex + 2).Trim();
if (!labels.ContainsKey(labelPart))
throw new Exception("Unknown LABEL in option: " + labelPart);
if (inMenu) menuItemsCount++;
compiledLines.Add("-" + textPart + "|" + labels[labelPart]);
}
else
{
throw new Exception("Bad option syntax: " + cmd);
}
}
else if (cmd.StartsWith("GOTO "))
{
string labelName = cmd.Substring(5).Trim();
if (!labels.ContainsKey(labelName))
throw new Exception("Unknown LABEL: " + labelName);
compiledLines.Add(">" + labels[labelName]);
}
else if (cmd.StartsWith("SAY ")) compiledLines.Add("@" + cmd.Substring(4));
else if (cmd == "WAIT") compiledLines.Add(".");
else Log("WARN: Ignored unknown command -> " + cmd);
}
if (inMenu)
throw new Exception("Unclosed MENU block. Missing ENDMENU.");
using (StreamWriter sw = new StreamWriter(outputPath, false, Encoding.UTF8))
{
sw.WriteLine("LCMC1");
foreach (string line in compiledLines)
sw.WriteLine(line);
}
Log("Compiled lines: " + compiledLines.Count);
Log("Labels: " + labels.Count + ", Functions: " + funcs.Count);
}
    }
}
