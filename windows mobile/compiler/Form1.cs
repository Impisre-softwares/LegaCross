using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Text;

namespace LegaCross_mCompiler
{
    public partial class Form1 : Form
    {
        private Button btnCompileDefault;
        private Button btnBrowse;
        private TextBox txtLog;
        private string appPath = "";

        public Form1()
        {
            this.Text = "LegaCross mCompiler";
            this.ClientSize = new Size(240, 320);
            this.BackColor = Color.FromArgb(30, 30, 30);

            appPath = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().GetName().CodeBase);

            Label lblTitle = new Label();
            lblTitle.Text = "LegaCross Mobile Compiler";
            lblTitle.ForeColor = Color.White;
            lblTitle.BackColor = Color.FromArgb(0, 0, 128);
            lblTitle.TextAlign = ContentAlignment.TopCenter;
            lblTitle.Location = new Point(0, 0);
            lblTitle.Size = new Size(240, 24);
            this.Controls.Add(lblTitle);

            btnCompileDefault = new Button();
            btnCompileDefault.Text = "Compile script.lcc";
            btnCompileDefault.Location = new Point(10, 32);
            btnCompileDefault.Size = new Size(220, 32);
            btnCompileDefault.Click += new EventHandler(BtnCompileDefault_Click);
            this.Controls.Add(btnCompileDefault);

            btnBrowse = new Button();
            btnBrowse.Text = "Select .lcc file...";
            btnBrowse.Location = new Point(10, 70);
            btnBrowse.Size = new Size(220, 32);
            btnBrowse.Click += new EventHandler(BtnBrowse_Click);
            this.Controls.Add(btnBrowse);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.Black;
            txtLog.ForeColor = Color.LightGreen;
            txtLog.Location = new Point(10, 110);
            txtLog.Size = new Size(220, 195);
            this.Controls.Add(txtLog);

            Log("Ready (.lcc -> .lccs)");
            Log("Folder: " + appPath);
        }

        private void Log(string msg)
        {
            txtLog.Text += msg + (char)13 + (char)10;
            txtLog.SelectionStart = txtLog.Text.Length;
            txtLog.ScrollToCaret();
        }

        private void BtnCompileDefault_Click(object sender, EventArgs e)
        {
            string inputFile = Path.Combine(appPath, "script.lcc");
            RunCompilation(inputFile);
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Filter = "LegaCross scripts (*.lcc)|*.lcc|All files (*.*)|*.*";
            if (ofd.ShowDialog() == DialogResult.OK)
            {
                RunCompilation(ofd.FileName);
            }
        }

        private void RunCompilation(string inputFile)
        {
            txtLog.Text = "";
            Log("Checking: " + Path.GetFileName(inputFile));

            if (!File.Exists(inputFile))
            {
                Log("ERROR: File not found!");
                return;
            }

            string outputFile = Path.ChangeExtension(inputFile, ".lccs");

            try
            {
                Compile(inputFile, outputFile);
                Log("SUCCESS!");
                Log("Saved: " + Path.GetFileName(outputFile));
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
            }
        }

        private void Compile(string inputPath, string outputPath)
        {
            List<string> rawLines = new List<string>();
            Dictionary<string, int> labels = new Dictionary<string, int>();
            Dictionary<string, int> funcs = new Dictionary<string, int>();

            // ПРОХОД 1: Очистка от комментариев и сбор адресов LABEL и FUNC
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

            // ПРОХОД 2: Токенизация и замена имен меток на номера строк
            List<string> compiledLines = new List<string>();
            bool inMenu = false;
            int menuItemsCount = 0;

            for (int i = 0; i < rawLines.Count; i++)
            {
                string cmd = rawLines[i];

                if (cmd == "!" || cmd == "(")
                {
                    compiledLines.Add(cmd);
                }
                else if (cmd.StartsWith("MODE "))
                {
                    compiledLines.Add("M" + cmd.Substring(5).Trim());
                }
                else if (cmd.StartsWith("BG "))
                {
                    compiledLines.Add("^" + cmd.Substring(3).Trim());
                }
                else if (cmd.StartsWith("CHAR "))
                {
                    compiledLines.Add("&" + cmd.Substring(5).Trim());
                }
                else if (cmd.StartsWith("MUSIC "))
                {
                    compiledLines.Add("~" + cmd.Substring(6).Trim());
                }
                else if (cmd == "STOPMUSIC")
                {
                    compiledLines.Add("_");
                }
                else if (cmd.StartsWith("SET "))
                {
                    compiledLines.Add("$" + cmd.Substring(4).Trim());
                }
                else if (cmd.StartsWith("ADD "))
                {
                    compiledLines.Add("+" + cmd.Substring(4).Trim());
                }
                else if (cmd.StartsWith("IF "))
                {
                    compiledLines.Add("%" + cmd.Substring(3).Trim());
                }
                else if (cmd == "ELSE")
                {
                    compiledLines.Add(":");
                }
                else if (cmd == "ENDIF")
                {
                    compiledLines.Add(";");
                }
                else if (cmd.StartsWith("WHILE "))
                {
                    compiledLines.Add("*" + cmd.Substring(6).Trim());
                }
                else if (cmd == "ENDWHILE")
                {
                    compiledLines.Add("/");
                }
                else if (cmd.StartsWith("CALL "))
                {
                    string funcName = cmd.Substring(5).Trim();
                    if (!funcs.ContainsKey(funcName))
                        throw new Exception("Unknown FUNC: " + funcName);
                    compiledLines.Add(")" + funcs[funcName]);
                }
                else if (cmd == "RETURN")
                {
                    compiledLines.Add("=");
                }
                else if (cmd == "CHOICE")
                {
                    compiledLines.Add("?");
                }
                else if (cmd == "MENU" || cmd.StartsWith("MENU "))
                {
                    if (inMenu)
                        throw new Exception("Nested MENU not allowed");
                    inMenu = true;
                    menuItemsCount = 0;
                    string menuTitle = cmd.Length > 4 ? cmd.Substring(5).Trim() : "";
                    compiledLines.Add("[" + menuTitle);
                }
                else if (cmd.StartsWith("MENUBG "))
                {
                    if (!inMenu)
                        throw new Exception("MENUBG outside MENU");
                    compiledLines.Add("]" + cmd.Substring(7).Trim());
                }
                else if (cmd == "ENDMENU")
                {
                    if (!inMenu)
                        throw new Exception("ENDMENU without MENU");
                    if (menuItemsCount == 0)
                        throw new Exception("Empty MENU");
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
else if (cmd.StartsWith("SAY "))
{
compiledLines.Add("@" + cmd.Substring(4));
}
else if (cmd == "WAIT")
{
compiledLines.Add(".");
}
else
{
Log("WARN: Ignored -> " + cmd);
}
}
if (inMenu)
throw new Exception("Unclosed MENU (missing ENDMENU)");
using (StreamWriter sw = new StreamWriter(outputPath, false, Encoding.UTF8))
{
sw.WriteLine("LCMC1");
foreach (string line in compiledLines)
{
sw.WriteLine(line);
}
}
Log("Lines: " + compiledLines.Count);
Log("Labels: " + labels.Count + ", Funcs: " + funcs.Count);
}
    }
}
