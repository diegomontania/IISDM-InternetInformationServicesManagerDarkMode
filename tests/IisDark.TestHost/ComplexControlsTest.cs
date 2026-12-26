using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal sealed class ComplexControlsForm : Form
    {
        internal ToolTip Tip;
    }

    internal sealed class ComplexSampleOptions
    {
        public ComplexSampleOptions()
        {
            Nome = "Exemplo";
            Ativo = true;
            Quantidade = 3;
        }

        public string Nome { get; set; }
        public bool Ativo { get; set; }
        public int Quantidade { get; set; }
    }

    internal static class ComplexControlsTest
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr windowHandle,
            uint message,
            IntPtr wParam,
            ref NativeRect rectangle);

        internal static ComplexControlsTestReport Run(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            ComplexControlsTestReport result = new ComplexControlsTestReport
            {
                MainTitle = "IisDark Complex Controls " + tag
            };
            ComplexControlsForm main = null;
            try
            {
                Application.EnableVisualStyles();
                result.Ready = HookRuntime.WaitUntilReady(5000);
                main = new ComplexControlsForm
                {
                    Text = result.MainTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(40, 40),
                    ClientSize = new Size(1020, 690),
                    BackColor = SystemColors.Control
                };
                main.Tip = new ToolTip();

                Panel host = new Panel
                {
                    Dock = DockStyle.Fill,
                    BackColor = SystemColors.Control
                };
                MenuStrip menu = new MenuStrip { Dock = DockStyle.Top };
                ToolStripMenuItem fileMenu = new ToolStripMenuItem("Arquivo");
                fileMenu.DropDownItems.Add(new ToolStripMenuItem("Novo"));
                fileMenu.DropDownItems.Add(new ToolStripMenuItem("Desabilitado") { Enabled = false });
                fileMenu.DropDownItems.Add(new ToolStripSeparator());
                fileMenu.DropDownItems.Add(new ToolStripMenuItem("Sair"));
                menu.Items.Add(fileMenu);
                main.MainMenuStrip = menu;

                StatusStrip status = new StatusStrip { Dock = DockStyle.Bottom };
                status.Items.Add(new ToolStripStatusLabel("Pronto"));

                ListView list = new ListView
                {
                    View = View.Details,
                    FullRowSelect = true,
                    MultiSelect = false,
                    HideSelection = false,
                    Location = new Point(10, 10),
                    Size = new Size(450, 180)
                };
                list.Columns.Add("Nome", 220);
                list.Columns.Add("Estado", 90);
                list.Columns.Add("Descrição", 130);
                ImageList images = new ImageList
                {
                    ImageSize = new Size(16, 16),
                    ColorDepth = ColorDepth.Depth32Bit
                };
                images.Images.Add(SystemIcons.Application.ToBitmap());
                list.SmallImageList = images;
                list.Items.Add(new ListViewItem(new string[] { "Site A", "Iniciado", "Principal" }, 0));
                list.Items.Add(new ListViewItem(new string[] { "Site B", "Parado", "Secundário" }, 0));
                list.Items.Add(new ListViewItem(new string[] { "Site C", "Iniciado", "Teste" }, 0));

                TreeView tree = new TreeView
                {
                    Location = new Point(470, 10),
                    Size = new Size(240, 180),
                    HideSelection = false
                };
                TreeNode root = new TreeNode("Servidor");
                root.Nodes.Add(new TreeNode("Sites"));
                root.Nodes.Add(new TreeNode("Application Pools"));
                tree.Nodes.Add(root);
                tree.ImageList = images;
                root.ImageIndex = 0;
                root.Nodes[0].ImageIndex = 0;
                root.Nodes[1].ImageIndex = 0;

                DataGridView grid = new DataGridView
                {
                    Location = new Point(720, 10),
                    Size = new Size(290, 180),
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    RowHeadersVisible = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    MultiSelect = false
                };
                grid.Columns.Add("Nome", "Nome");
                grid.Columns.Add("Valor", "Valor");
                grid.Rows.Add("Um", "1");
                grid.Rows.Add("Dois", "2");
                grid.Rows.Add("Três", "3");

                PropertyGrid propertyGrid = new PropertyGrid
                {
                    Location = new Point(10, 200),
                    Size = new Size(450, 250),
                    SelectedObject = new ComplexSampleOptions()
                };

                TabControl tabs = new TabControl
                {
                    Location = new Point(470, 200),
                    Size = new Size(300, 250)
                };
                TabPage generalPage = new TabPage("Geral");
                generalPage.Controls.Add(new Label
                {
                    Text = "Página geral",
                    AutoSize = true,
                    Location = new Point(12, 16)
                });
                TabPage advancedPage = new TabPage("Avançado");
                advancedPage.Controls.Add(new Label
                {
                    Text = "Página avançada",
                    AutoSize = true,
                    Location = new Point(12, 16)
                });
                advancedPage.Controls.Add(new CheckBox
                {
                    Text = "Ativar opção",
                    AutoSize = true,
                    Location = new Point(12, 44)
                });
                tabs.TabPages.Add(generalPage);
                tabs.TabPages.Add(advancedPage);

                ComboBox combo = new ComboBox
                {
                    Location = new Point(790, 205),
                    Size = new Size(210, 24),
                    DropDownStyle = ComboBoxStyle.DropDownList
                };
                combo.Items.Add("Primeira opção");
                combo.Items.Add("Segunda opção");
                combo.Items.Add("Terceira opção");
                combo.SelectedIndex = 1;

                Button imageButton = new Button
                {
                    Location = new Point(790, 245),
                    Size = new Size(210, 32),
                    Text = "Ação com ícone",
                    Image = SystemIcons.Application.ToBitmap(),
                    ImageAlign = ContentAlignment.MiddleLeft,
                    TextAlign = ContentAlignment.MiddleRight
                };
                ContextMenuStrip context = new ContextMenuStrip();
                context.Items.Add(new ToolStripMenuItem("Abrir"));
                context.Items.Add(new ToolStripMenuItem("Desabilitado") { Enabled = false });
                context.Items.Add(new ToolStripSeparator());
                context.Items.Add(new ToolStripMenuItem("Sair"));
                imageButton.ContextMenuStrip = context;
                main.Tip.SetToolTip(imageButton, "Tooltip escuro do botão");

                LinkLabel link = new LinkLabel
                {
                    Text = "Link de ajuda",
                    AutoSize = true,
                    Location = new Point(790, 292)
                };
                Label tipLabel = new Label
                {
                    Text = "Controles complexos",
                    AutoSize = true,
                    Location = new Point(790, 325)
                };
                ToolStrip navigationStrip = new ToolStrip
                {
                    Location = new Point(790, 360),
                    Size = new Size(210, 30),
                    GripStyle = ToolStripGripStyle.Hidden,
                    RenderMode = ToolStripRenderMode.Professional
                };
                ToolStripButton backButton = new ToolStripButton
                {
                    Name = "_backButton",
                    AutoSize = false,
                    Size = new Size(28, 26)
                };
                ToolStripButton forwardButton = new ToolStripButton
                {
                    Name = "_forwardButton",
                    AutoSize = false,
                    Size = new Size(28, 26)
                };
                navigationStrip.Items.Add(backButton);
                navigationStrip.Items.Add(forwardButton);

                Label disabledLabel = new Label
                {
                    Text = "Validation key",
                    AutoSize = true,
                    Location = new Point(470, 460),
                    Enabled = false
                };
                Button disabledButton = new Button
                {
                    Text = "Edit...",
                    Location = new Point(470, 495),
                    Size = new Size(110, 30),
                    Enabled = false
                };
                CheckBox disabledCheck = new CheckBox
                {
                    Text = "Deny IP addresses based on the number of failed login attempts",
                    AutoSize = true,
                    Location = new Point(600, 460),
                    Enabled = false
                };
                TextBox disabledTextBox = new TextBox
                {
                    Text = "30",
                    Location = new Point(600, 495),
                    Size = new Size(110, 27),
                    BorderStyle = BorderStyle.None,
                    Enabled = false
                };
                ListView groupedList = new ListView
                {
                    View = View.Details,
                    ShowGroups = true,
                    Location = new Point(10, 458),
                    Size = new Size(440, 70)
                };
                groupedList.Columns.Add("Item", 400);
                ListViewGroup firstGroup = new ListViewGroup("Grupo A");
                ListViewGroup secondGroup = new ListViewGroup("Grupo B");
                groupedList.Groups.Add(firstGroup);
                groupedList.Groups.Add(secondGroup);
                groupedList.Items.Add(new ListViewItem("Item A", firstGroup));
                groupedList.Items.Add(new ListViewItem("Item B", secondGroup));

                GroupBox captionGroup = new GroupBox
                {
                    Text = "Título do grupo",
                    Location = new Point(10, 535),
                    Size = new Size(440, 105)
                };
                CheckBox checkedCheck = new CheckBox
                {
                    Text = "Opção marcada",
                    AutoSize = true,
                    Checked = true,
                    Location = new Point(12, 24)
                };
                RadioButton checkedRadio = new RadioButton
                {
                    Text = "Opção selecionada",
                    AutoSize = true,
                    Checked = true,
                    Location = new Point(12, 50)
                };
                Label groupLabel = new Label
                {
                    Text = "Conteúdo",
                    AutoSize = true,
                    Location = new Point(220, 27)
                };
                captionGroup.Controls.Add(checkedCheck);
                captionGroup.Controls.Add(checkedRadio);
                captionGroup.Controls.Add(groupLabel);

                host.Controls.Add(list);
                host.Controls.Add(tree);
                host.Controls.Add(grid);
                host.Controls.Add(propertyGrid);
                host.Controls.Add(tabs);
                host.Controls.Add(combo);
                host.Controls.Add(imageButton);
                host.Controls.Add(link);
                host.Controls.Add(tipLabel);
                host.Controls.Add(navigationStrip);
                host.Controls.Add(disabledLabel);
                host.Controls.Add(disabledButton);
                host.Controls.Add(disabledCheck);
                host.Controls.Add(disabledTextBox);
                host.Controls.Add(groupedList);
                host.Controls.Add(captionGroup);
                main.Controls.Add(host);
                main.Controls.Add(menu);
                main.Controls.Add(status);

                main.Show();
                result.MainHwnd = main.Handle;
                PumpFor(900);
                captionGroup.ForeColor = Color.Black;
                captionGroup.Invalidate();
                PumpFor(100);

                list.Focus();
                list.Items[1].Selected = true;
                list.Items[1].Focused = true;
                list.FocusedItem = list.Items[1];
                PumpFor(150);

                tree.SelectedNode = root.Nodes[0];
                root.Expand();
                tree.Focus();
                PumpFor(150);

                tabs.SelectedIndex = 1;
                combo.Focus();
                combo.SelectedIndex = 2;
                grid.CurrentCell = grid.Rows[1].Cells[0];
                grid.Rows[1].Selected = true;
                PumpFor(400);

                context.Show(imageButton, new Point(0, imageButton.Height));
                PumpFor(350);
                result.ContextShown = context.Visible;
                result.ContextRenderer = RendererName(context.Renderer);
                result.ContextBack = Hex(context.BackColor);
                result.ContextItemFore = context.Items.Count > 0
                    ? Hex(context.Items[0].ForeColor)
                    : string.Empty;
                result.ContextHwnd = context.Handle;
                // O dropdown é fechado pelo Form; Close manual aqui provocava
                // uma exceção nativa no encerramento do processo.

                result.ListOwnerDraw = list.OwnerDraw;
                result.ListItems = list.Items.Count;
                result.ListColumns = list.Columns.Count;
                result.ListSelected = list.SelectedItems.Count;
                result.ListSelectedIndex = list.SelectedIndices.Count > 0
                    ? list.SelectedIndices[0]
                    : -1;
                result.TreeDrawMode = tree.DrawMode.ToString();
                result.TreeHotTracking = tree.HotTracking;
                result.TreeExpanded = root.IsExpanded;
                result.TreeSelected = tree.SelectedNode == null ? string.Empty : tree.SelectedNode.Text;

                result.GridHeadersVisual = grid.EnableHeadersVisualStyles;
                result.GridBackground = Hex(grid.BackgroundColor);
                result.GridLine = Hex(grid.GridColor);
                result.GridBack = Hex(grid.DefaultCellStyle.BackColor);
                result.GridFore = Hex(grid.DefaultCellStyle.ForeColor);
                result.GridSelectionBack = Hex(grid.DefaultCellStyle.SelectionBackColor);
                result.GridSelectionFore = Hex(grid.DefaultCellStyle.SelectionForeColor);
                result.GridAlternatingBack = Hex(grid.AlternatingRowsDefaultCellStyle.BackColor);
                result.GridHeaderBack = Hex(grid.ColumnHeadersDefaultCellStyle.BackColor);

                result.PropertyBack = Hex(propertyGrid.BackColor);
                result.PropertyViewBack = Hex(propertyGrid.ViewBackColor);
                result.PropertyCategory = Hex(propertyGrid.CategoryForeColor);
                result.PropertyCommandsBack = Hex(propertyGrid.CommandsBackColor);
                result.PropertyHelpBack = Hex(propertyGrid.HelpBackColor);
                result.PropertyLine = Hex(propertyGrid.LineColor);

                result.TabsDrawMode = tabs.DrawMode.ToString();
                result.TabsSelected = tabs.SelectedIndex;
                result.TabsBack = Hex(tabs.BackColor);
                result.TabPageBack = Hex(tabs.SelectedTab.BackColor);

                result.ComboDrawMode = combo.DrawMode.ToString();
                result.ComboFlatStyle = combo.FlatStyle.ToString();
                result.ComboBack = Hex(combo.BackColor);
                result.ComboFore = Hex(combo.ForeColor);
                result.ComboSelected = combo.SelectedIndex;

                result.MenuRenderer = RendererName(ToolStripManager.Renderer);
                result.MenuBack = Hex(menu.BackColor);
                result.MenuItemFore = menu.Items.Count > 0
                    ? Hex(menu.Items[0].ForeColor)
                    : string.Empty;
                result.StatusBack = Hex(status.BackColor);
                result.ToolTipOwnerDraw = main.Tip.OwnerDraw;
                result.ToolTipBack = Hex(main.Tip.BackColor);
                result.ToolTipFore = Hex(main.Tip.ForeColor);
                result.ImagePresent = imageButton.Image != null;
                result.ListImages = list.SmallImageList == null ? 0 : list.SmallImageList.Images.Count;
                result.LinkColor = Hex(link.LinkColor);
                result.NavRenderer = RendererName(navigationStrip.Renderer);
                result.NavBackImage = backButton.Image != null;
                result.NavForwardImage = forwardButton.Image != null;

                CaptureScreenshot(main, result, delegate(Bitmap bitmap)
                {
                    result.DisabledLabelBrightest = BrightestInControl(bitmap, main, disabledLabel);
                    result.DisabledButtonBrightest = BrightestInControl(bitmap, main, disabledButton);
                    result.DisabledTextBoxBrightest = BrightestInControl(bitmap, main, disabledTextBox);
                    result.DisabledButtonDarkPixels = DarkPixelsInControl(bitmap, main, disabledButton, 0, 0);
                    result.DisabledCheckDarkPixels = DarkPixelsInControl(bitmap, main, disabledCheck, 20, 0);
                    result.DisabledCheckNativeLayout = NativeButtonLayoutReport(disabledCheck);
                    result.CheckedCheckAccentPixels = AccentPixelsInControl(
                        bitmap,
                        main,
                        checkedCheck);
                    result.CheckedRadioAccentPixels = AccentPixelsInControl(
                        bitmap,
                        main,
                        checkedRadio);
                    result.GroupBoxCaptionBrightPixels = BrightPixelsInGroupBoxCaption(
                        bitmap,
                        main,
                        captionGroup);
                    int linePixels;
                    string lineBrightest;
                    MeasureGroupHeaderLine(
                        bitmap,
                        main,
                        groupedList,
                        firstGroup,
                        out linePixels,
                        out lineBrightest);
                    result.GroupHeaderLinePixels = linePixels;
                    result.GroupHeaderLineBrightest = lineBrightest;
                });

                main.Close();
                PumpFor(300);
                result.MainClosed = true;
                context.Dispose();
                main.Tip.Dispose();
                images.Dispose();
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }
            finally
            {
                try
                {
                    if (main != null)
                    {
                        main.Dispose();
                    }
                }
                catch
                {
                }

                try
                {
                    result.Shutdown = HookRuntime.Shutdown(5000);
                }
                catch
                {
                }
            }

            return result;
        }

        private static string RendererName(ToolStripRenderer renderer)
        {
            return renderer == null ? string.Empty : renderer.GetType().Name;
        }

        private static void CaptureScreenshot(
            Form form,
            ComplexControlsTestReport result,
            Action<Bitmap> afterDraw)
        {
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                long bright = 0;
                long samples = 0;
                double sum = 0;
                for (int y = 0; y < bitmap.Height; y += 7)
                {
                    for (int x = 0; x < bitmap.Width; x += 7)
                    {
                        Color color = bitmap.GetPixel(x, y);
                        sum += (color.R + color.G + color.B) / 3.0;
                        if (color.R > 200 && color.G > 200 && color.B > 200)
                        {
                            bright++;
                        }
                        samples++;
                    }
                }

                result.ScreenshotWidth = bitmap.Width;
                result.ScreenshotHeight = bitmap.Height;
                result.ScreenshotBrightFraction = samples == 0
                    ? "0"
                    : ((double)bright / samples).ToString("0.0000", CultureInfo.InvariantCulture);
                result.ScreenshotMeanLuma = samples == 0
                    ? "0"
                    : (sum / samples).ToString("0.00", CultureInfo.InvariantCulture);
                if (afterDraw != null)
                {
                    afterDraw(bitmap);
                }
                string screenshotPath = Environment.GetEnvironmentVariable("IISDARK_TESTHOST_SCREENSHOT");
                if (!string.IsNullOrEmpty(screenshotPath))
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
                        bitmap.Save(screenshotPath, System.Drawing.Imaging.ImageFormat.Png);
                        result.ScreenshotSaved = true;
                    }
                    catch (Exception exception)
                    {
                        result.ScreenshotError = exception.Message;
                    }
                }
            }
        }

        private static string Hex(Color color)
        {
            return color.ToArgb().ToString("X8");
        }

        private static string BrightestInControl(Bitmap bitmap, Form form, Control control, int inset = 0)
        {
            Point screen = control.PointToScreen(Point.Empty);
            int left = Math.Max(0, screen.X - form.Left + inset);
            int top = Math.Max(0, screen.Y - form.Top + inset);
            int right = Math.Min(bitmap.Width, screen.X - form.Left + control.Width - inset);
            int bottom = Math.Min(bitmap.Height, screen.Y - form.Top + control.Height - inset);
            int best = -1;
            Color bestColor = Color.Black;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    Color color = bitmap.GetPixel(x, y);
                    int brightness = color.R + color.G + color.B;
                    if (brightness > best)
                    {
                        best = brightness;
                        bestColor = color;
                    }
                }
            }

            return Hex(bestColor);
        }

        private static int DarkPixelsInControl(
            Bitmap bitmap,
            Form form,
            Control control,
            int leftInset,
            int rightInset)
        {
            Point screen = control.PointToScreen(Point.Empty);
            int left = Math.Max(0, screen.X - form.Left + leftInset);
            int top = Math.Max(0, screen.Y - form.Top);
            int right = Math.Min(bitmap.Width, screen.X - form.Left + control.Width - rightInset);
            int bottom = Math.Min(bitmap.Height, screen.Y - form.Top + control.Height);
            int count = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    Color color = bitmap.GetPixel(x, y);
                    if ((color.R + color.G + color.B) / 3 < 30)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private static int AccentPixelsInControl(Bitmap bitmap, Form form, Control control)
        {
            Point screen = control.PointToScreen(Point.Empty);
            int left = Math.Max(0, screen.X - form.Left);
            int top = Math.Max(0, screen.Y - form.Top);
            int right = Math.Min(bitmap.Width, left + Math.Min(30, control.Width));
            int bottom = Math.Min(bitmap.Height, top + control.Height);
            int count = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    Color color = bitmap.GetPixel(x, y);
                    if (color.B >= 200 && color.G >= 120 && color.B > color.R + 60)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static int BrightPixelsInGroupBoxCaption(
            Bitmap bitmap,
            Form form,
            GroupBox groupBox)
        {
            bool visualStyles = Application.RenderWithVisualStyles;
            TextFormatFlags flags = TextFormatFlags.TextBoxControl
                | TextFormatFlags.WordBreak
                | TextFormatFlags.PreserveGraphicsClipping
                | TextFormatFlags.PreserveGraphicsTranslateTransform
                | TextFormatFlags.HidePrefix;
            Size measured = TextRenderer.MeasureText(
                groupBox.Text,
                groupBox.Font,
                new Size(
                    Math.Max(0, groupBox.Width - (visualStyles ? 14 : 16)),
                    groupBox.Height),
                flags);
            Point screen = groupBox.PointToScreen(Point.Empty);
            int left = Math.Max(0, screen.X - form.Left + (visualStyles ? 6 : 8));
            int top = Math.Max(0, screen.Y - form.Top);
            int right = Math.Min(bitmap.Width, left + measured.Width + 2);
            int bottom = Math.Min(bitmap.Height, top + measured.Height);
            int count = 0;
            for (int y = top; y < bottom; y++)
            {
                for (int x = left; x < right; x++)
                {
                    Color color = bitmap.GetPixel(x, y);
                    if (color.R >= 150 && color.G >= 150 && color.B >= 150)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static void MeasureGroupHeaderLine(
            Bitmap bitmap,
            Form form,
            ListView listView,
            ListViewGroup group,
            out int brightPixels,
            out string brightest)
        {
            brightPixels = 0;
            brightest = string.Empty;
            Rectangle header = GetGroupHeaderRectangle(listView, group);
            if (header.Width <= 0 || header.Height <= 0)
            {
                return;
            }

            int textWidth;
            using (Font headerFont = new Font(
                listView.Font,
                listView.Font.Style | FontStyle.Bold))
            {
                textWidth = TextRenderer.MeasureText(
                    group.Header,
                    headerFont,
                    Size.Empty,
                    TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.NoPadding).Width;
            }

            int availableWidth = header.Width - 4 - 28;
            int textAreaWidth = Math.Min(textWidth + 10, Math.Max(0, availableWidth));
            int start = header.Left + 4 + textAreaWidth + 6;
            int end = header.Right - 28;
            int y = header.Top + (header.Height / 2);
            Point origin = listView.PointToScreen(Point.Empty);
            int bitmapX = origin.X - form.Left;
            int bitmapY = origin.Y - form.Top;
            int best = -1;
            for (int x = start; x < end; x++)
            {
                Color color = bitmap.GetPixel(bitmapX + x, bitmapY + y);
                int brightness = (color.R + color.G + color.B) / 3;
                if (brightness >= 55)
                {
                    brightPixels++;
                }

                if (brightness > best)
                {
                    best = brightness;
                    brightest = Hex(color);
                }
            }
        }

        private static Rectangle GetGroupHeaderRectangle(
            ListView listView,
            ListViewGroup group)
        {
            FieldInfo idField = typeof(ListViewGroup).GetField(
                "id",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (idField == null)
            {
                return Rectangle.Empty;
            }

            object idValue = idField.GetValue(group);
            if (!(idValue is int))
            {
                return Rectangle.Empty;
            }

            NativeRect rectangle = new NativeRect();
            rectangle.Top = 1;
            IntPtr result = SendMessage(
                listView.Handle,
                0x1062,
                new IntPtr((int)idValue),
                ref rectangle);
            if (result == IntPtr.Zero)
            {
                return Rectangle.Empty;
            }

            return Rectangle.FromLTRB(
                rectangle.Left,
                rectangle.Top,
                rectangle.Right,
                rectangle.Bottom);
        }

        private static string NativeButtonLayoutReport(ButtonBase button)
        {
            try
            {
                Type support = typeof(HookRuntime).Assembly.GetType(
                    "IisDark.Hook.ComplexThemeSupport",
                    false);
                MethodInfo method = support == null
                    ? null
                    : support.GetMethod(
                        "TryGetNativeButtonTextBounds",
                        BindingFlags.Static | BindingFlags.NonPublic);
                if (method == null)
                {
                    return "method-missing";
                }

                using (Graphics graphics = button.CreateGraphics())
                {
                    PaintEventArgs paintEvent = new PaintEventArgs(graphics, button.ClientRectangle);
                    object[] arguments = new object[] { button, paintEvent, null };
                    bool success = (bool)method.Invoke(null, arguments);
                    if (!success)
                    {
                        return "False";
                    }

                    Rectangle bounds = (Rectangle)arguments[2];
                    return "True:" + bounds.X + "," + bounds.Y + "," + bounds.Width + "," + bounds.Height;
                }
            }
            catch (Exception exception)
            {
                return "Error:" + exception.GetType().Name;
            }
        }


        private static void PumpFor(int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
    }

    internal sealed class ComplexControlsTestReport
    {
        internal string MainTitle;
        internal IntPtr MainHwnd;
        internal bool Ready;
        internal bool MainClosed;
        internal bool Shutdown;
        internal string Error;
        internal string ScreenshotError;
        internal bool ScreenshotSaved;
        internal int ScreenshotWidth;
        internal int ScreenshotHeight;
        internal string ScreenshotBrightFraction;
        internal string ScreenshotMeanLuma;

        internal bool ListOwnerDraw;
        internal int ListItems;
        internal int ListColumns;
        internal int ListSelected;
        internal int ListSelectedIndex;
        internal string TreeDrawMode;
        internal bool TreeHotTracking;
        internal bool TreeExpanded;
        internal string TreeSelected;

        internal bool GridHeadersVisual;
        internal string GridBackground;
        internal string GridLine;
        internal string GridBack;
        internal string GridFore;
        internal string GridSelectionBack;
        internal string GridSelectionFore;
        internal string GridAlternatingBack;
        internal string GridHeaderBack;

        internal string PropertyBack;
        internal string PropertyViewBack;
        internal string PropertyCategory;
        internal string PropertyCommandsBack;
        internal string PropertyHelpBack;
        internal string PropertyLine;

        internal string TabsDrawMode;
        internal int TabsSelected;
        internal string TabsBack;
        internal string TabPageBack;
        internal string ComboDrawMode;
        internal string ComboFlatStyle;
        internal string ComboBack;
        internal string ComboFore;
        internal int ComboSelected;

        internal bool ContextShown;
        internal IntPtr ContextHwnd;
        internal string ContextRenderer;
        internal string ContextBack;
        internal string ContextItemFore;
        internal string MenuRenderer;
        internal string MenuBack;
        internal string MenuItemFore;
        internal string StatusBack;
        internal bool ToolTipOwnerDraw;
        internal string ToolTipBack;
        internal string ToolTipFore;
        internal bool ImagePresent;
        internal int ListImages;
        internal string LinkColor;
        internal string NavRenderer;
        internal bool NavBackImage;
        internal bool NavForwardImage;
        internal string DisabledLabelBrightest;
        internal string DisabledButtonBrightest;
        internal string DisabledTextBoxBrightest;
        internal int DisabledButtonDarkPixels;
        internal int DisabledCheckDarkPixels;
        internal string DisabledCheckNativeLayout;
        internal int CheckedCheckAccentPixels;
        internal int CheckedRadioAccentPixels;
        internal int GroupBoxCaptionBrightPixels;
        internal int GroupHeaderLinePixels;
        internal string GroupHeaderLineBrightest;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("complexTestMainTitle=" + MainTitle);
            builder.AppendLine("complexTestMainHwnd=0x" + MainHwnd.ToInt64().ToString("X"));
            builder.AppendLine("complexTestReady=" + Ready);
            builder.AppendLine("complexTestMainClosed=" + MainClosed);
            builder.AppendLine("complexTestShutdown=" + Shutdown);
            builder.AppendLine("complexTestError=" + (Error ?? string.Empty));
            builder.AppendLine("complexTestScreenshotError=" + (ScreenshotError ?? string.Empty));
            builder.AppendLine("complexTestScreenshotSaved=" + ScreenshotSaved);
            builder.AppendLine("complexTestScreenshotWidth=" + ScreenshotWidth);
            builder.AppendLine("complexTestScreenshotHeight=" + ScreenshotHeight);
            builder.AppendLine("complexTestScreenshotBrightFraction=" + ScreenshotBrightFraction);
            builder.AppendLine("complexTestScreenshotMeanLuma=" + ScreenshotMeanLuma);
            builder.AppendLine("complexTestListOwnerDraw=" + ListOwnerDraw);
            builder.AppendLine("complexTestListItems=" + ListItems);
            builder.AppendLine("complexTestListColumns=" + ListColumns);
            builder.AppendLine("complexTestListSelected=" + ListSelected);
            builder.AppendLine("complexTestListSelectedIndex=" + ListSelectedIndex);
            builder.AppendLine("complexTestTreeDrawMode=" + TreeDrawMode);
            builder.AppendLine("complexTestTreeHotTracking=" + TreeHotTracking);
            builder.AppendLine("complexTestTreeExpanded=" + TreeExpanded);
            builder.AppendLine("complexTestTreeSelected=" + TreeSelected);
            builder.AppendLine("complexTestGridHeadersVisual=" + GridHeadersVisual);
            builder.AppendLine("complexTestGridBackground=" + GridBackground);
            builder.AppendLine("complexTestGridLine=" + GridLine);
            builder.AppendLine("complexTestGridBack=" + GridBack);
            builder.AppendLine("complexTestGridFore=" + GridFore);
            builder.AppendLine("complexTestGridSelectionBack=" + GridSelectionBack);
            builder.AppendLine("complexTestGridSelectionFore=" + GridSelectionFore);
            builder.AppendLine("complexTestGridAlternatingBack=" + GridAlternatingBack);
            builder.AppendLine("complexTestGridHeaderBack=" + GridHeaderBack);
            builder.AppendLine("complexTestPropertyBack=" + PropertyBack);
            builder.AppendLine("complexTestPropertyViewBack=" + PropertyViewBack);
            builder.AppendLine("complexTestPropertyCategory=" + PropertyCategory);
            builder.AppendLine("complexTestPropertyCommandsBack=" + PropertyCommandsBack);
            builder.AppendLine("complexTestPropertyHelpBack=" + PropertyHelpBack);
            builder.AppendLine("complexTestPropertyLine=" + PropertyLine);
            builder.AppendLine("complexTestTabsDrawMode=" + TabsDrawMode);
            builder.AppendLine("complexTestTabsSelected=" + TabsSelected);
            builder.AppendLine("complexTestTabsBack=" + TabsBack);
            builder.AppendLine("complexTestTabPageBack=" + TabPageBack);
            builder.AppendLine("complexTestComboDrawMode=" + ComboDrawMode);
            builder.AppendLine("complexTestComboFlatStyle=" + ComboFlatStyle);
            builder.AppendLine("complexTestComboBack=" + ComboBack);
            builder.AppendLine("complexTestComboFore=" + ComboFore);
            builder.AppendLine("complexTestComboSelected=" + ComboSelected);
            builder.AppendLine("complexTestContextShown=" + ContextShown);
            builder.AppendLine("complexTestContextHwnd=0x" + ContextHwnd.ToInt64().ToString("X"));
            builder.AppendLine("complexTestContextRenderer=" + ContextRenderer);
            builder.AppendLine("complexTestContextBack=" + ContextBack);
            builder.AppendLine("complexTestContextItemFore=" + ContextItemFore);
            builder.AppendLine("complexTestMenuRenderer=" + MenuRenderer);
            builder.AppendLine("complexTestMenuBack=" + MenuBack);
            builder.AppendLine("complexTestMenuItemFore=" + MenuItemFore);
            builder.AppendLine("complexTestStatusBack=" + StatusBack);
            builder.AppendLine("complexTestToolTipOwnerDraw=" + ToolTipOwnerDraw);
            builder.AppendLine("complexTestToolTipBack=" + ToolTipBack);
            builder.AppendLine("complexTestToolTipFore=" + ToolTipFore);
            builder.AppendLine("complexTestImagePresent=" + ImagePresent);
            builder.AppendLine("complexTestListImages=" + ListImages);
            builder.AppendLine("complexTestLinkColor=" + LinkColor);
            builder.AppendLine("complexTestNavRenderer=" + NavRenderer);
            builder.AppendLine("complexTestNavBackImage=" + NavBackImage);
            builder.AppendLine("complexTestNavForwardImage=" + NavForwardImage);
            builder.AppendLine("complexTestDisabledLabelBrightest=" + DisabledLabelBrightest);
            builder.AppendLine("complexTestDisabledButtonBrightest=" + DisabledButtonBrightest);
            builder.AppendLine("complexTestDisabledTextBoxBrightest=" + DisabledTextBoxBrightest);
            builder.AppendLine("complexTestDisabledButtonDarkPixels=" + DisabledButtonDarkPixels);
            builder.AppendLine("complexTestDisabledCheckDarkPixels=" + DisabledCheckDarkPixels);
            builder.AppendLine("complexTestDisabledCheckNativeLayout=" + DisabledCheckNativeLayout);
            builder.AppendLine("complexTestCheckedCheckAccentPixels=" + CheckedCheckAccentPixels);
            builder.AppendLine("complexTestCheckedRadioAccentPixels=" + CheckedRadioAccentPixels);
            builder.AppendLine("complexTestGroupBoxCaptionBrightPixels=" + GroupBoxCaptionBrightPixels);
            builder.AppendLine("complexTestGroupHeaderLinePixels=" + GroupHeaderLinePixels);
            builder.AppendLine("complexTestGroupHeaderLineBrightest=" + (GroupHeaderLineBrightest ?? string.Empty));
            return builder.ToString();
        }
    }

}
