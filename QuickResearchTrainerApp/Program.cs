using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuickResearchTrainerApp {

	internal static class Program {
		[STAThread]
		private static void Main() {
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			Application.Run(new TrainerForm());
		}
	}

	internal sealed class TrainerForm : Form {
		private const int HotkeyId = 0x4A31;
                private const int StockHotkeyId = 0x4A32;
		private const int WmHotkey = 0x0312;
		private const uint ModControl = 0x0002;
		private const uint ModShift = 0x0004;
		private const uint ModNoRepeat = 0x4000;
		private const uint Vk1 = 0x31;
                private const uint Vk2 = 0x32;
		private const int SwRestore = 9;
		private readonly Label m_status;
		private readonly Button m_finishButton;
                private readonly Button m_stockButton;
		private bool m_hotkeyRegistered;
                private bool m_stockHotkeyRegistered;
                private readonly ComboBox m_products = new ComboBox();
                private readonly NumericUpDown m_amount = new NumericUpDown();
                private readonly Button m_add = new Button();
                private readonly NumericUpDown m_unityAmount = new NumericUpDown();
                private readonly CheckBox m_freezeUnity = new CheckBox();
                private readonly Label m_unityStatus = new Label();
                private readonly System.Windows.Forms.Timer m_poll = new System.Windows.Forms.Timer();
                private string m_requestId;
                private DateTime m_sentAt;
                private string m_catalog = "";
                private static string ExchangeDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Captain of Industry", "QuickResearchTrainer");

		public TrainerForm() {
			Text = "Quick Research Trainer";
			Width = 410;
                        Height = 570;
                        MinimumSize = new System.Drawing.Size(410, 570);
			StartPosition = FormStartPosition.CenterScreen;
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;

			var installButton = new Button {
				Text = "Install / Update Game Bridge",
				Width = 340,
				Height = 38,
				Left = 26,
				Top = 20,
				Font = new System.Drawing.Font("Segoe UI", 9F)
			};
			installButton.Click += delegate { InstallBridge(); };
			Controls.Add(installButton);

			m_finishButton = new Button {
				Text = "Finish Research (Ctrl+Alt+F12)",
				Width = 340,
				Height = 48,
				Left = 26,
				Top = 67,
				Font = new System.Drawing.Font("Segoe UI", 11F)
			};
			m_finishButton.Click += delegate { SendFinishCommand(); };
			Controls.Add(m_finishButton);

                        m_stockButton = new Button {
                                Text = "Add 100 Stock (Ctrl+Alt+F11)",
                                Width = 340,
                                Height = 48,
                                Left = 26,
                                Top = 120,
                                Font = new System.Drawing.Font("Segoe UI", 10F)
                        };
                        m_stockButton.Click += delegate { SendStockCommand(); };
                        Controls.Add(m_stockButton);

			m_status = new Label {
				Text = "Starting global shortcut…",
				Left = 27,
                                Top = 436,
				Width = 350,
				Height = 50,
				Font = new System.Drawing.Font("Segoe UI", 9F)
			};
			Controls.Add(m_status);

			var note = new Label {
                                Text = "CTRL + ALT + F12: finish current research\r\nCTRL + ALT + F11: add 100 to each resource type already in stock.",
				Left = 27,
                                Top = 492,
				Width = 350,
                                Height = 42,
				Font = new System.Drawing.Font("Segoe UI", 8F)
			};
			Controls.Add(note);
                        Controls.Add(new Label { Text = "Resource (type to search)", Left = 26, Top = 182, Width = 340 });
                        m_products.SetBounds(26, 205, 340, 28);
                        m_products.DropDownStyle = ComboBoxStyle.DropDown;
                        m_products.FormattingEnabled = true;
                        m_products.Format += delegate(object sender, ListControlConvertEventArgs args) {
                                string id = args.ListItem as string;
                                if (id != null) args.Value = id.StartsWith("Product_", StringComparison.Ordinal) ? id.Substring(8) : id;
                        };
                        m_products.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                        m_products.AutoCompleteSource = AutoCompleteSource.ListItems;
                        Controls.Add(m_products);
                        Controls.Add(new Label { Text = "Amount to add", Left = 26, Top = 241, Width = 140 });
                        m_amount.SetBounds(26, 264, 130, 28);
                        m_amount.Minimum = 1;
                        m_amount.Maximum = 1000000;
                        m_amount.Value = 100;
                        m_amount.ThousandsSeparator = true;
                        Controls.Add(m_amount);
                        m_add.Text = "Add Selected Resource";
                        m_add.SetBounds(170, 259, 196, 38);
                        m_add.Enabled = false;
                        m_add.Click += delegate { AddSelectedResource(); };
                        Controls.Add(m_add);
                        Controls.Add(new Label { Text = "List loads after the updated mod starts with your save.", Left = 26, Top = 307, Width = 350, Height = 25 });
                        Controls.Add(new Label { Text = "Unity value to hold", Left = 26, Top = 339, Width = 150 });
                        m_unityAmount.SetBounds(26, 363, 130, 28);
                        m_unityAmount.Minimum = 0;
                        m_unityAmount.Maximum = 1000000;
                        m_unityAmount.Value = 100;
                        m_unityAmount.ThousandsSeparator = true;
                        Controls.Add(m_unityAmount);
                        m_freezeUnity.Text = "Freeze Unity";
                        m_freezeUnity.SetBounds(178, 362, 180, 28);
                        Controls.Add(m_freezeUnity);
                        m_unityStatus.SetBounds(26, 397, 340, 32);
                        m_unityStatus.Text = "Unity freeze is off.";
                        Controls.Add(m_unityStatus);
                        m_freezeUnity.CheckedChanged += delegate { UpdateUnityFreeze(); };
                        m_unityAmount.ValueChanged += delegate { if (m_freezeUnity.Checked) UpdateUnityFreeze(); };
                        m_poll.Interval = 1000;
                        m_poll.Tick += delegate { PollBridge(); };
                        m_poll.Start();
		}

                private void PollBridge() {
                        try {
                                if (m_freezeUnity.Checked) {
                                        string unityStatus = Path.Combine(ExchangeDir, "unity-status.txt");
                                        if (File.Exists(unityStatus) && File.GetLastWriteTimeUtc(unityStatus) > DateTime.UtcNow.AddSeconds(-3)) m_unityStatus.Text = File.ReadAllText(unityStatus);
                                        else m_unityStatus.Text = "Waiting for updated Unity bridge...";
                                }
                                string path = Path.Combine(ExchangeDir, "products.txt");
                                if (File.Exists(path)) {
                                        string catalog = File.ReadAllText(path);
                                        if (catalog != m_catalog) {
                                                string selected = m_products.Text;
                                                m_products.Items.Clear();
                                                m_products.Items.AddRange(catalog.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Cast<object>().ToArray());
                                                m_catalog = catalog;
                                                if (m_products.Items.Contains(selected)) m_products.SelectedItem = selected;
                                                else if (m_products.Items.Count > 0) m_products.SelectedIndex = 0;
                                        }
                                }
                                m_add.Enabled = m_products.Items.Count > 0 && m_requestId == null;
                                if (m_requestId != null) {
                                        string result = Path.Combine(ExchangeDir, "result.txt");
                                        if (File.Exists(result)) {
                                                string[] lines = File.ReadAllLines(result);
                                                if (lines.Length >= 2 && (lines[0] == m_requestId || lines[0] == "ERROR")) {
                                                        m_status.Text = lines[1].Replace("Product_", "");
                                                        m_requestId = null;
                                                }
                                        }
                                        if (m_requestId != null && (DateTime.UtcNow - m_sentAt).TotalSeconds > 8) {
                                                m_status.Text = "No reply from game. Update the bridge, restart and load your save, then try again.";
                                                m_requestId = null;
                                                File.Delete(Path.Combine(ExchangeDir, "request.txt"));
                                        }
                                }
                        } catch (IOException) { }
                }

                private void UpdateUnityFreeze() {
                        try {
                                Directory.CreateDirectory(ExchangeDir);
                                string path = Path.Combine(ExchangeDir, "freeze-unity.txt");
                                if (m_freezeUnity.Checked) {
                                        File.WriteAllText(path, ((int)m_unityAmount.Value).ToString());
                                        m_unityStatus.Text = "Waiting for game to hold Unity...";
                                } else {
                                        File.Delete(path);
                                        m_unityStatus.Text = "Unity freeze is off.";
                                }
                        } catch (Exception ex) { m_unityStatus.Text = ex.Message; }
                }

                private void AddSelectedResource() {
                        string productId = m_products.SelectedItem as string;
                        if (productId == null) productId = m_products.Items.Cast<string>().FirstOrDefault(id => string.Equals(id.StartsWith("Product_", StringComparison.Ordinal) ? id.Substring(8) : id, m_products.Text, StringComparison.OrdinalIgnoreCase));
                        if (productId == null) {
                                m_status.Text = "Select a resource from the list.";
                                return;
                        }
                        try {
                                Directory.CreateDirectory(ExchangeDir);
                                File.Delete(Path.Combine(ExchangeDir, "result.txt"));
                                m_requestId = Guid.NewGuid().ToString("N");
                                m_sentAt = DateTime.UtcNow;
                                string pending = Path.Combine(ExchangeDir, "request.tmp");
                                File.WriteAllLines(pending, new[] { m_requestId, productId, ((int)m_amount.Value).ToString() });
                                File.Delete(Path.Combine(ExchangeDir, "request.txt"));
                                File.Move(pending, Path.Combine(ExchangeDir, "request.txt"));
                                m_add.Enabled = false;
                                m_status.Text = "Waiting for game to add selected resource...";
                        } catch (Exception ex) {
                                m_requestId = null;
                                m_status.Text = "Could not request resource: " + ex.Message;
                        }
                }

		protected override void OnShown(EventArgs e) {
			base.OnShown(e);
			m_hotkeyRegistered = true; // Shortcut is handled directly by the game mod.
                        m_stockHotkeyRegistered = true; // Shortcut is handled directly by the game mod.
			RefreshStatus();
		}

		protected override void WndProc(ref Message message) {
			if (message.Msg == WmHotkey && message.WParam.ToInt32() == HotkeyId) {
				SendFinishCommand();
				return;
			}
                        if (message.Msg == WmHotkey && message.WParam.ToInt32() == StockHotkeyId) {
                                SendStockCommand();
                                return;
                        }
			base.WndProc(ref message);
		}

		protected override void OnFormClosed(FormClosedEventArgs e) {
                        try { File.Delete(Path.Combine(ExchangeDir, "freeze-unity.txt")); } catch (IOException) { }
                        m_poll.Dispose();
			if (m_hotkeyRegistered) {
				// No global hotkey: the game handles CTRL + ALT + F12.
			}
                        if (m_stockHotkeyRegistered) {
                                // No global hotkey: the game handles CTRL + ALT + F11.
                        }
			base.OnFormClosed(e);
		}

		private void SendFinishCommand() {
                        SendBridgeCommand(0x7B, "Shortcut sent. Check the game's research panel.");
                }

                private void SendStockCommand() {
                        SendBridgeCommand(0x7A, "Shortcut sent. Check your inventory; stocked product types each gain 100 units.");
                }

                private void SendBridgeCommand(ushort bridgeKey, string successMessage) {
			if (!BridgeInstalled()) {
				RefreshStatus();
				return;
			}

			IntPtr gameWindow = FindGameWindow();
			if (gameWindow == IntPtr.Zero) {
				m_status.Text = "Captain of Industry is not running or its window was not found.";
				return;
			}

			IntPtr previousWindow = GetForegroundWindow();
			ShowWindow(gameWindow, SwRestore);
			SetForegroundWindow(gameWindow);
			Thread.Sleep(180);
			if (GetForegroundWindow() != gameWindow) {
				m_status.Text = "Windows would not focus the game. Click the game once, then try again.";
				return;
			}

                        if (!SendGameBridgeShortcut(bridgeKey)) {
				m_status.Text = "Could not send the shortcut to the game.";
				return;
			}

                        m_status.Text = successMessage;
			if (previousWindow != IntPtr.Zero && previousWindow != gameWindow) {
				SetForegroundWindow(previousWindow);
			}
		}

		private void InstallBridge() {
			DialogResult choice = MessageBox.Show(
				"This installs or updates Quick Research Trainer in Captain of Industry's Mods folder. " +
                                "Using the research shortcut in a normal save switches it to Sandbox mode. The stock shortcut does not. Continue?",
				"Install game bridge",
				MessageBoxButtons.YesNo,
				MessageBoxIcon.Warning);
			if (choice != DialogResult.Yes) {
				return;
			}

			try {
				string modDirectory = Path.Combine(
					Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
					"Captain of Industry", "Mods", "QuickResearchTrainer");
				Directory.CreateDirectory(modDirectory);
				CopyEmbeddedResource("QuickResearchTrainer.dll", Path.Combine(modDirectory, "QuickResearchTrainer.dll"));
				CopyEmbeddedResource("QuickResearchTrainer.manifest.json", Path.Combine(modDirectory, "manifest.json"));
				m_status.Text = "Bridge installed. Restart the game, enable the mod for your save, then use the shortcut.";
			} catch (Exception ex) {
				m_status.Text = "Could not install the bridge: " + ex.Message;
			}
		}

		private static void CopyEmbeddedResource(string resourceName, string destination) {
			using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)) {
				if (input == null) {
					throw new FileNotFoundException("Embedded trainer file is missing: " + resourceName);
				}
				using (FileStream output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None)) {
					input.CopyTo(output);
				}
			}
		}

		private static bool BridgeInstalled() {
			string modDirectory = Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
				"Captain of Industry", "Mods", "QuickResearchTrainer");
			return File.Exists(Path.Combine(modDirectory, "QuickResearchTrainer.dll")) &&
				File.Exists(Path.Combine(modDirectory, "manifest.json"));
		}

		private void RefreshStatus() {
			m_finishButton.Enabled = BridgeInstalled();
                        m_stockButton.Enabled = BridgeInstalled();
			string hotkey = m_hotkeyRegistered
				? "CTRL + ALT + F12 is ready. "
				: "Could not register CTRL + ALT + F12; another app may use it. ";
                        hotkey += m_stockHotkeyRegistered
                                ? "CTRL + ALT + F11 is ready. "
                                : "Could not register CTRL + ALT + F11; another app may use it. ";
			m_status.Text = BridgeInstalled()
				? hotkey + "Click a button, or press the shortcut while the game is focused."
				: hotkey + "Install the game bridge first.";
		}

		private static IntPtr FindGameWindow() {
			IntPtr found = IntPtr.Zero;
			EnumWindows(delegate(IntPtr window, IntPtr state) {
				if (!IsWindowVisible(window)) {
					return true;
				}
				var title = new StringBuilder(256);
				GetWindowText(window, title, title.Capacity);
				if (title.ToString().IndexOf("Captain of Industry", StringComparison.OrdinalIgnoreCase) >= 0) {
					found = window;
					return false;
				}
				return true;
			}, IntPtr.Zero);
			return found;
		}

                private static bool SendGameBridgeShortcut(ushort functionKey) {
                        // The game mod binds CTRL + ALT + F12 for research and F11 for stock.
                        ushort[] keys = { 0x11, 0x12, functionKey, functionKey, 0x12, 0x11 };
			INPUT[] inputs = new INPUT[keys.Length];
			for (int i = 0; i < keys.Length; i++) {
				inputs[i].type = 1;
				inputs[i].union.keyboard.virtualKey = keys[i];
				inputs[i].union.keyboard.flags = i >= 3 ? 0x0002u : 0u;
			}
                        INPUT[] down = inputs.Take(3).ToArray();
                        INPUT[] up = inputs.Skip(3).ToArray();
                        bool sent = SendInput(3, down, Marshal.SizeOf(typeof(INPUT))) == 3;
                        Thread.Sleep(100);
                        bool released = SendInput(3, up, Marshal.SizeOf(typeof(INPUT))) == 3;
                        Thread.Sleep(100);
                        return sent && released;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct INPUT {
			public uint type;
			public INPUTUNION union;
		}

		[StructLayout(LayoutKind.Explicit, Size = 32)]
		private struct INPUTUNION {
			[FieldOffset(0)] public KEYBDINPUT keyboard;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct KEYBDINPUT {
			public ushort virtualKey;
			public ushort scanCode;
			public uint flags;
			public uint time;
			public UIntPtr extraInfo;
		}

		private delegate bool EnumWindowsProc(IntPtr window, IntPtr state);

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);
		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool UnregisterHotKey(IntPtr window, int id);
		[DllImport("user32.dll")]
		private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr state);
		[DllImport("user32.dll")]
		private static extern bool IsWindowVisible(IntPtr window);
		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();
		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(IntPtr window);
		[DllImport("user32.dll")]
		private static extern bool ShowWindow(IntPtr window, int command);
		[DllImport("user32.dll", SetLastError = true)]
		private static extern uint SendInput(uint count, INPUT[] inputs, int inputSize);
	}
}
