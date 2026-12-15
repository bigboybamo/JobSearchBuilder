using JobSearchBuilder.Models;
using JobSearchBuilder.Interfaces;
using JobSearchBuilder.Services;
using JobSearchBuilder.Services.Providers;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace JobSearchBuilder
{
    public partial class MainForm : Form
    {
        private readonly AppSettings _config;
        private readonly IProfileStore _store;
        private readonly QueryBuilder _queryBuilder;
        private readonly ApplicantProfileStore _applicantStore;
        private ILlmProvider _provider;
        private Label _lblModelId;

        private SearchProfile _workingProfile;
        private bool _isDirty;
        private bool _isLoading;
        private QueryResult _lastQueryResult;
        private ComboBox _cboLocationPicker;
        private Timer _suggestionDebounce;
        private FlowLayoutPanel _activeSuggPanel;
        private FlowLayoutPanel _activeChipPanel;
        private TextBox _activeAddBox;
        private string _activeSuggCategory;
        private List<FlowLayoutPanel> _aiSuggestionPanels;
        private int _suggestionRequestVersion;
        private bool _suppressSuggestionTextChanged;
        private PromptLoader _promptLoader;
        private bool _activeSuggIsExclude;
        private Panel _pnlReviewResult;
        private Button _btnReviewQuery;
        private Button _btnChooseTabs;
        private Button _btnDescribeRole;
        private Button _btnBulkDescribe;
        private Button _btnCopyFrom;
        private Panel _pnlAtsRangeBar;
        private FlowLayoutPanel _flpAtsRangeButtons;
        private bool _suppressAtsGroupChecks;
        private List<Control> _widthSyncedSections;
        private int _sectionWidth;

        // Width used until the editor is laid out for the first time.
        private const int DefaultSectionWidth = 880;
        private const int MinimumSectionWidth = 420;
        private const int ChipPanelMinHeight = 32;
        private const int AddRowMinHeight = 30;
        // flpEditor sits inside pnlScroll's left padding and each section
        // carries the default 3px FlowLayoutPanel margin on both sides.
        private const int SectionMarginAllowance = 10;

        public MainForm()
        {
            _config = AppSettingsLoader.Load();
            _store = new LoggingProfileStore(new SqlProfileStore(new SqlConnectionFactory(_config.ConnectionString)));
            _queryBuilder = new QueryBuilder(_config.AtsSourceGroups);
            _applicantStore = new ApplicantProfileStore();
            try
            {
                _provider = LlmProviderFactory.Create(_config);
                AppLog.Info("AI", "ProviderSelection", "Active provider: " + DescribeProvider(_provider));
            }
            catch (Exception ex)
            {
                AppLog.Error("AI", "ProviderSelection", "AI provider init failed.", ex);
                _provider = null;
            }
            _workingProfile = new SearchProfile();

            InitializeComponent();   
            PostInitialize();      
            _isDirty = false;        

            PopulateProfileList();
            if (lstProfiles.Items.Count > 0)
                lstProfiles.SelectedIndex = 0;

            LoadCountriesAsync();
        }

        //Post-initialization UI setup: populating dropdowns, styling, wiring up events that require controls to be created first.
        private void PostInitialize()
        {
            btnSaveProfile.BringToFront();
            txtQueryPreview.BringToFront(); 
            // Seniority combo items
            foreach (string level in _config.SeniorityLevels)
                cboSeniority.Items.Add(level);
            if (cboSeniority.Items.Count > 0)
                cboSeniority.SelectedIndex = 0;

            // ATS groups checklist — capped so lower sets can be brought into
            // view inside the list when a range button is clicked.
            foreach (AtsSourceGroup g in _config.AtsSourceGroups)
                clbAtsGroups.Items.Add(g, false);
            int visibleAtsRows = Math.Min(_config.AtsSourceGroups.Count, 10);
            clbAtsGroups.Height = (visibleAtsRows * 22) + 6;
            AddAtsRangeButtons();

            // Section headers and chip panel styling
            ConfigureSectionHeader(lblStackHeader, "TECH STACK");
            ConfigureSectionHeader(lblRolesHeader, "ROLES");
            ConfigureSectionHeader(lblLocationsHeader, "LOCATIONS");
            ConfigureSectionHeader(lblVisaHeader, "VISA FILTERS");
            ConfigureSectionHeader(lblRemoteHeader, "REMOTE / HYBRID");
            ConfigureSectionHeader(lblTimezoneHeader, "TIMEZONE");
            ConfigureSectionHeader(lblExcludeHeader, "EXCLUDE TERMS  (added as -\"term\" to block unwanted results)");
            lblExcludeHeader.ForeColor = Color.FromArgb(180, 50, 50);

            ConfigureChipPanel(flpStack);
            ConfigureChipPanel(flpRoles);
            ConfigureChipPanel(flpLocations);
            ConfigureChipPanel(flpVisa);
            ConfigureChipPanel(flpRemote);
            ConfigureChipPanel(flpTimezone);
            ConfigureChipPanel(flpExclude);
            flpExclude.BackColor = Color.FromArgb(255, 248, 248);

            AddClearAllButton(lblStackHeader, flpStack);
            AddClearAllButton(lblRolesHeader, flpRoles);
            AddClearAllButton(lblLocationsHeader, flpLocations);
            AddClearAllButton(lblVisaHeader, flpVisa);
            AddClearAllButton(lblRemoteHeader, flpRemote);
            AddClearAllButton(lblTimezoneHeader, flpTimezone);
            AddClearAllButton(lblExcludeHeader, flpExclude);

            AddChipClipboardMenu(flpStack);
            AddChipClipboardMenu(flpRoles);
            AddChipClipboardMenu(flpLocations);
            AddChipClipboardMenu(flpVisa);
            AddChipClipboardMenu(flpRemote);
            AddChipClipboardMenu(flpTimezone);
            AddChipClipboardMenu(flpExclude, isExclude: true);

            // Suggestion buttons for each keyword section
            List<string> stackSugg = new List<string> { "C#", ".NET", "ASP.NET Core", "Azure", "React", "TypeScript", "Python", "Java" };
            List<string> roleSugg = new List<string>(_config.CommonRoles);
            List<string> visaSugg = new List<string>(_config.CommonVisaTerms);
            List<string> remoteSugg = new List<string>(_config.CommonRemoteTerms);
            List<string> excludeSugg = new List<string>(_config.CommonExcludeTerms);
            List<string> timezoneSugg = new List<string>(_config.CommonTimezoneTerms);

            AddSuggestionButtons(flpStackAddRow, flpStack, txtAddStack, stackSugg);
            AddSuggestionButtons(flpRolesAddRow, flpRoles, txtAddRole, roleSugg);
            AddSuggestionButtons(flpVisaAddRow, flpVisa, txtAddVisa, visaSugg);
            AddSuggestionButtons(flpRemoteAddRow, flpRemote, txtAddRemote, remoteSugg);
            AddSuggestionButtons(flpTimezoneAddRow, flpTimezone, txtAddTimezone, timezoneSugg);
            AddSuggestionButtons(flpExcludeAddRow, flpExclude, txtAddExclude, excludeSugg, isExclude: true);

            // Locations: searchable dropdown populated async from CountryService
            _cboLocationPicker = new ComboBox
            {
                Width = 260,
                Font = new Font("Segoe UI", 9f),
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.CustomSource,
                Margin = new Padding(0, 0, 8, 0)
            };
            _cboLocationPicker.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(_cboLocationPicker.Text))
                {
                    AddChip(flpLocations, _cboLocationPicker.Text.Trim());
                    _cboLocationPicker.Text = string.Empty;
                    e.SuppressKeyPress = true;
                    MarkDirtyAndRebuild();
                }
            };
            _cboLocationPicker.SelectionChangeCommitted += (s, e) =>
            {
                if (_cboLocationPicker.SelectedItem != null)
                {
                    AddChip(flpLocations, _cboLocationPicker.SelectedItem.ToString());
                    _cboLocationPicker.SelectedIndex = -1;
                    _cboLocationPicker.Text = string.Empty;
                    MarkDirtyAndRebuild();
                }
            };
            flpLocationsAddRow.Controls.Add(_cboLocationPicker);

            // Wire up Enter-key handler for each add-box
            WireAddBox(txtAddStack, flpStack);
            WireAddBox(txtAddRole, flpRoles);
            WireAddBox(txtAddVisa, flpVisa);
            WireAddBox(txtAddRemote, flpRemote);
            WireAddBox(txtAddTimezone, flpTimezone);
            WireAddBox(txtAddExclude, flpExclude, isExclude: true);

            _suggestionDebounce = new Timer { Interval = 300 };
            _suggestionDebounce.Tick += SuggestionDebounce_Tick;
            _promptLoader = new PromptLoader();
            _aiSuggestionPanels = new List<FlowLayoutPanel>();
            WireAiSuggestions();

            AddDescribeRoleButton();
            AddBulkDescribeButton();
            AddCopyFromButton();
            pnlEditor.SizeChanged += (s, e) => LayoutTopActionButtons();
            LayoutTopActionButtons();

            Panel pnlFooter = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BackColor = Color.FromArgb(240, 242, 248),
                Padding = new Padding(8, 0, 12, 0)
            };

            Label lblProviderCaption = new Label
            {
                Text = "Provider:",
                AutoSize = true,
                Font = new Font("Segoe UI", 8f),
                ForeColor = Color.FromArgb(100, 100, 120),
                TextAlign = ContentAlignment.MiddleLeft
            };
            lblProviderCaption.Top = (pnlFooter.Height - lblProviderCaption.PreferredHeight) / 2;
            lblProviderCaption.Left = 8;

            ComboBox cboProvider = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8f),
                Width = 110
            };
            cboProvider.Items.AddRange(new object[] { "Anthropic", "OpenAI", "Gemini" });
            int providerIdx = cboProvider.Items.IndexOf(_provider != null ? _provider.ProviderName : "Anthropic");
            cboProvider.SelectedIndex = providerIdx >= 0 ? providerIdx : 0;
            cboProvider.Top = (pnlFooter.Height - cboProvider.Height) / 2;
            cboProvider.Left = lblProviderCaption.Left + lblProviderCaption.PreferredWidth + 4;

            _lblModelId = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 100, 120),
                Text = _provider != null ? DescribeDefaultModel(_provider) : string.Empty
            };
            _lblModelId.Top = (pnlFooter.Height - _lblModelId.PreferredHeight) / 2;
            _lblModelId.Left = cboProvider.Left + cboProvider.Width + 10;

            cboProvider.SelectedIndexChanged += (s, e) =>
            {
                string selected = cboProvider.SelectedItem.ToString();
                try
                {
                    _provider = LlmProviderFactory.Create(_config, selected);
                    _lblModelId.Text = DescribeDefaultModel(_provider);
                    AppLog.Info("AI", "ProviderSelection", "Switched provider: " + DescribeProvider(_provider));
                }
                catch (Exception ex)
                {
                    AppLog.Error("AI", "ProviderSelection", "Provider switch to " + selected + " failed.", ex);
                    _provider = null;
                    _lblModelId.Text = "unavailable";
                }
            };

            Button btnMyDetails = new Button
            {
                Text = "My Details",
                Dock = DockStyle.Right,
                Width = 92,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(240, 242, 248),
                ForeColor = Color.FromArgb(37, 99, 235),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            btnMyDetails.FlatAppearance.BorderSize = 0;
            btnMyDetails.Click += btnMyDetails_Click;

            pnlFooter.Controls.Add(lblProviderCaption);
            pnlFooter.Controls.Add(cboProvider);
            pnlFooter.Controls.Add(_lblModelId);
            pnlFooter.Controls.Add(btnMyDetails);
            this.Controls.Add(pnlFooter);

            AddReviewQueryPanel();
            AddReviewQueryButton();
            AddChooseTabsButton();

            InitializeSectionLayout();
        }

        // -------------------------------------------------------------------
        // Editor section layout
        //
        // A FlowLayoutPanel with AutoSize on is measured against an unbounded
        // width by its parent, so it lays every chip out on one line and grows
        // sideways instead of wrapping. Capping MaximumSize.Width forces the
        // wrap; MaximumSize.Height stays 0 so the panel is free to grow taller
        // as rows are added. Widths are recomputed whenever the editor resizes
        // so the wrap point follows the visible width.
        // -------------------------------------------------------------------

        private void InitializeSectionLayout()
        {
            FlowLayoutPanel[] addRows = new FlowLayoutPanel[]
            {
                flpStackAddRow, flpRolesAddRow, flpLocationsAddRow, flpVisaAddRow,
                flpRemoteAddRow, flpTimezoneAddRow, flpExcludeAddRow
            };

            // Suggestion buttons wrap the same way the chips do, rather than
            // being clipped by a fixed row height.
            foreach (FlowLayoutPanel row in addRows)
            {
                row.FlowDirection = FlowDirection.LeftToRight;
                row.WrapContents = true;
                row.AutoSize = true;
                row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                row.MinimumSize = new Size(0, AddRowMinHeight);
            }

            _widthSyncedSections = new List<Control>
            {
                lblAtsHeader, clbAtsGroups, pnlAtsSpacer,
                lblStackHeader, flpStack,
                lblRolesHeader, flpRoles,
                lblLocationsHeader, flpLocations,
                lblVisaHeader, flpVisa,
                lblRemoteHeader, flpRemote,
                lblTimezoneHeader, flpTimezone,
                lblExcludeHeader, flpExclude
            };
            _widthSyncedSections.AddRange(addRows);
            if (_aiSuggestionPanels != null)
                _widthSyncedSections.AddRange(_aiSuggestionPanels);

            pnlScroll.SizeChanged += pnlScroll_SizeChanged;
            LayoutEditorSections();
        }

        private void pnlScroll_SizeChanged(object sender, EventArgs e)
        {
            LayoutEditorSections();
        }

        private void LayoutEditorSections()
        {
            if (_widthSyncedSections == null)
                return;

            // Reserve the vertical scrollbar unconditionally — measuring the
            // client area instead would change the answer each time the
            // scrollbar appeared or vanished.
            int available = pnlScroll.Width
                            - pnlScroll.Padding.Horizontal
                            - SystemInformation.VerticalScrollBarWidth
                            - SectionMarginAllowance;

            if (available < MinimumSectionWidth)
                available = MinimumSectionWidth;
            if (available == _sectionWidth)
                return;

            _sectionWidth = available;

            flpEditor.SuspendLayout();
            try
            {
                foreach (Control section in _widthSyncedSections)
                    ApplySectionWidth(section, available);
            }
            finally
            {
                flpEditor.ResumeLayout(true);
            }
        }

        private void ApplySectionWidth(Control section, int width)
        {
            FlowLayoutPanel flow = section as FlowLayoutPanel;
            if (flow != null && flow.AutoSize)
            {
                flow.MinimumSize = new Size(width, flow.MinimumSize.Height);
                flow.MaximumSize = new Size(width, 0);
            }

            section.Width = width;
        }

        private void LayoutAtsRangeBar()
        {
            if (_pnlAtsRangeBar == null || _flpAtsRangeButtons == null)
                return;

            int width = pnlScroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            if (width < MinimumSectionWidth)
                width = MinimumSectionWidth;

            _pnlAtsRangeBar.Location = pnlScroll.Location;
            _pnlAtsRangeBar.Width = width;
            _flpAtsRangeButtons.Width = width - _pnlAtsRangeBar.Padding.Horizontal;
            _flpAtsRangeButtons.MaximumSize = new Size(_flpAtsRangeButtons.Width, 0);

            int height = Math.Max(38, _flpAtsRangeButtons.PreferredSize.Height + _pnlAtsRangeBar.Padding.Vertical);
            _pnlAtsRangeBar.Height = height;

            int editorTop = height + 4;
            if (flpEditor.Top != editorTop)
                flpEditor.Top = editorTop;

            _pnlAtsRangeBar.BringToFront();
        }

        private void LayoutTopActionButtons()
        {
            int right = 12;
            int gap = 8;
            int top = Math.Max(6, (tblTopRow.Height - btnSaveProfile.Height) / 2);
            int reservedWidth = btnSaveProfile.Width + (3 * gap) + 126 + 126 + 110 + 24;

            tblTopRow.Padding = new Padding(4, 4, reservedWidth, 4);

            btnSaveProfile.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSaveProfile.Top = top;
            btnSaveProfile.Left = pnlEditor.ClientSize.Width - btnSaveProfile.Width - right;

            if (_btnDescribeRole != null)
            {
                _btnDescribeRole.Top = top;
                _btnDescribeRole.Left = btnSaveProfile.Left - _btnDescribeRole.Width - gap;
            }

            if (_btnBulkDescribe != null)
            {
                _btnBulkDescribe.Top = top;
                _btnBulkDescribe.Left = _btnDescribeRole.Left - _btnBulkDescribe.Width - gap;
            }

            if (_btnCopyFrom != null)
            {
                _btnCopyFrom.Top = top;
                _btnCopyFrom.Left = _btnBulkDescribe.Left - _btnCopyFrom.Width - gap;
            }
        }

        private void AddAtsRangeButtons()
        {
            _pnlAtsRangeBar = new Panel
            {
                BackColor = Color.FromArgb(245, 246, 250),
                Padding = new Padding(4, 4, 4, 4)
            };

            _flpAtsRangeButtons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };

            const int rangeSize = 4;
            for (int startIndex = 0; startIndex < _config.AtsSourceGroups.Count; startIndex += rangeSize)
            {
                List<AtsSourceGroup> range = _config.AtsSourceGroups
                    .Skip(startIndex)
                    .Take(rangeSize)
                    .ToList();

                if (range.Count == 0)
                    continue;

                int firstId = range.First().Id;
                int lastId = range.Last().Id;
                Button button = CreateAtsRangeButton(firstId, lastId);
                button.Tag = new AtsRangeButtonInfo(firstId, lastId);
                button.Click += (s, e) => SelectAtsRange(firstId, lastId);
                _flpAtsRangeButtons.Controls.Add(button);
            }

            _pnlAtsRangeBar.Controls.Add(_flpAtsRangeButtons);
            pnlEditor.Controls.Add(_pnlAtsRangeBar);
            pnlScroll.SizeChanged += (s, e) => LayoutAtsRangeBar();
            pnlScroll.LocationChanged += (s, e) => LayoutAtsRangeBar();
            LayoutAtsRangeBar();
            SyncAtsRangeButtons();
        }

        private static Button CreateAtsRangeButton(int firstId, int lastId)
        {
            string label = firstId == lastId
                ? "Set " + firstId
                : "Sets " + firstId + "-" + lastId;

            Button button = new Button
            {
                Text = label,
                AutoSize = true,
                BackColor = Color.FromArgb(240, 243, 255),
                ForeColor = Color.FromArgb(37, 99, 235),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Height = 26,
                Margin = new Padding(0, 0, 6, 4),
                Padding = new Padding(8, 2, 8, 2),
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(145, 170, 235);
            button.FlatAppearance.BorderSize = 1;
            return button;
        }

        private void SelectAtsRange(int firstId, int lastId)
        {
            bool shouldCheck = !AreAllAtsGroupsChecked(firstId, lastId);

            _suppressAtsGroupChecks = true;
            clbAtsGroups.BeginUpdate();
            try
            {
                for (int i = 0; i < clbAtsGroups.Items.Count; i++)
                {
                    AtsSourceGroup group = clbAtsGroups.Items[i] as AtsSourceGroup;
                    if (group != null && group.Id >= firstId && group.Id <= lastId)
                        clbAtsGroups.SetItemChecked(i, shouldCheck);
                }
            }
            finally
            {
                clbAtsGroups.EndUpdate();
                _suppressAtsGroupChecks = false;
            }

            ScrollAtsRangeIntoView(firstId);
            SyncAtsRangeButtons();
            MarkDirtyAndRebuild();
        }

        private bool AreAllAtsGroupsChecked(int firstId, int lastId)
        {
            bool found = false;
            for (int i = 0; i < clbAtsGroups.Items.Count; i++)
            {
                AtsSourceGroup group = clbAtsGroups.Items[i] as AtsSourceGroup;
                if (group == null || group.Id < firstId || group.Id > lastId)
                    continue;

                found = true;
                if (!clbAtsGroups.GetItemChecked(i))
                    return false;
            }

            return found;
        }

        private void ScrollAtsRangeIntoView(int firstId)
        {
            int firstIndex = -1;
            for (int i = 0; i < clbAtsGroups.Items.Count; i++)
            {
                AtsSourceGroup group = clbAtsGroups.Items[i] as AtsSourceGroup;
                if (group != null && group.Id == firstId)
                {
                    firstIndex = i;
                    break;
                }
            }

            if (firstIndex < 0)
                return;

            clbAtsGroups.TopIndex = firstIndex;

            int targetY = flpEditor.Top + lblAtsHeader.Top;
            if (_pnlAtsRangeBar != null)
                targetY -= _pnlAtsRangeBar.Height + 8;

            if (targetY < 0)
                targetY = 0;

            pnlScroll.AutoScrollPosition = new Point(0, targetY);
            if (_pnlAtsRangeBar != null)
                _pnlAtsRangeBar.BringToFront();
        }

        private void SyncAtsRangeButtons()
        {
            if (_flpAtsRangeButtons == null)
                return;

            foreach (Control control in _flpAtsRangeButtons.Controls)
            {
                Button button = control as Button;
                AtsRangeButtonInfo info = button != null ? button.Tag as AtsRangeButtonInfo : null;
                if (button == null || info == null)
                    continue;

                bool allChecked = AreAllAtsGroupsChecked(info.FirstId, info.LastId);
                bool anyChecked = IsAnyAtsGroupChecked(info.FirstId, info.LastId);
                ApplyAtsRangeButtonStyle(button, allChecked, anyChecked);
            }
        }

        private bool IsAnyAtsGroupChecked(int firstId, int lastId)
        {
            for (int i = 0; i < clbAtsGroups.Items.Count; i++)
            {
                AtsSourceGroup group = clbAtsGroups.Items[i] as AtsSourceGroup;
                if (group != null && group.Id >= firstId && group.Id <= lastId && clbAtsGroups.GetItemChecked(i))
                    return true;
            }

            return false;
        }

        private static void ApplyAtsRangeButtonStyle(Button button, bool allChecked, bool anyChecked)
        {
            if (allChecked)
            {
                button.BackColor = Color.FromArgb(37, 99, 235);
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Color.FromArgb(37, 99, 235);
                return;
            }

            if (anyChecked)
            {
                button.BackColor = Color.FromArgb(225, 235, 255);
                button.ForeColor = Color.FromArgb(30, 70, 150);
                button.FlatAppearance.BorderColor = Color.FromArgb(90, 130, 220);
                return;
            }

            button.BackColor = Color.FromArgb(240, 243, 255);
            button.ForeColor = Color.FromArgb(37, 99, 235);
            button.FlatAppearance.BorderColor = Color.FromArgb(145, 170, 235);
        }


        private void AddDescribeRoleButton()
        {
            _btnDescribeRole = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.FromArgb(80, 70, 180),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(btnSaveProfile.Left - 132, btnSaveProfile.Top),
                Name = "btnDescribeRole",
                Size = new Size(126, 28),
                TabIndex = 4,
                Text = "Describe Role",
                UseVisualStyleBackColor = false
            };
            _btnDescribeRole.Click += btnDescribeRole_Click;
            pnlEditor.Controls.Add(_btnDescribeRole);
            _btnDescribeRole.BringToFront();
        }

        private void AddBulkDescribeButton()
        {
            _btnBulkDescribe = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.FromArgb(80, 70, 180),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(btnSaveProfile.Left - 266, btnSaveProfile.Top),
                Name = "btnBulkDescribe",
                Size = new Size(126, 28),
                TabIndex = 3,
                Text = "Bulk Describe",
                UseVisualStyleBackColor = false
            };
            _btnBulkDescribe.Click += btnBulkDescribe_Click;
            pnlEditor.Controls.Add(_btnBulkDescribe);
            _btnBulkDescribe.BringToFront();
        }

        private void AddCopyFromButton()
        {
            _btnCopyFrom = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.FromArgb(65, 105, 190),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(btnSaveProfile.Left - 384, btnSaveProfile.Top),
                Name = "btnCopyFrom",
                Size = new Size(110, 28),
                TabIndex = 2,
                Text = "Copy From...",
                UseVisualStyleBackColor = false
            };
            _btnCopyFrom.Click += btnCopyFrom_Click;
            pnlEditor.Controls.Add(_btnCopyFrom);
            _btnCopyFrom.BringToFront();
        }

        private void AddReviewQueryPanel()
        {
            _pnlReviewResult = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                BackColor = Color.FromArgb(30, 30, 45),
                Padding = new Padding(12, 4, 12, 4),
                Visible = false
            };

            pnlPreview.Controls.Add(_pnlReviewResult);
        }

        private void AddReviewQueryButton()
        {
            _btnReviewQuery = new Button
            {
                Text = "Review Query",
                BackColor = Color.FromArgb(50, 100, 55),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Size = new Size(120, 28),
                Margin = new Padding(0, 0, 6, 0)
            };
            _btnReviewQuery.Click += btnReviewQuery_Click;
            flpPreviewButtons.Controls.Add(_btnReviewQuery);
        }

        private void AddChooseTabsButton()
        {
            _btnChooseTabs = new Button
            {
                Text = "Choose Tabs",
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Size = new Size(160, 28),
                Margin = new Padding(0, 0, 6, 0)
            };
            _btnChooseTabs.Click += btnChooseTabs_Click;
            flpPreviewButtons.Controls.Add(_btnChooseTabs);
        }

        private async void LoadCountriesAsync()
        {
            AppLog.Info("Countries", "LoadCountries", "Started.");
            try
            {
                List<string> countries = await Task.Run(() => new CountryService().GetCountries());

                AutoCompleteStringCollection source = new AutoCompleteStringCollection();
                source.AddRange(countries.ToArray());
                _cboLocationPicker.AutoCompleteCustomSource = source;

                _cboLocationPicker.Items.AddRange(countries.ToArray());
                AppLog.Info("Countries", "LoadCountries", "Completed. Count: " + countries.Count);
            }
            catch (Exception ex)
            {
                AppLog.Warning("Countries", "LoadCountries", "Failed; location picker has no country list.", ex);
                // Fall back silently — user can still type a location manually
            }
        }

        private void AddSuggestionButtons(FlowLayoutPanel addRow, FlowLayoutPanel chipPanel,
                                          TextBox addBox, List<string> suggestions, bool isExclude = false)
        {
            Color btnBack = isExclude ? Color.FromArgb(255, 240, 240) : Color.FromArgb(240, 243, 255);
            Color btnFore = isExclude ? Color.FromArgb(180, 50, 50)   : Color.FromArgb(37, 99, 235);

            foreach (string suggestion in suggestions.Take(8))
            {
                string sug = suggestion;
                Button btn = new Button
                {
                    Text = sug,
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = btnBack,
                    ForeColor = btnFore,
                    Font = new Font("Segoe UI", 8.5f),
                    Cursor = Cursors.Hand,
                    Height = 26,
                    Padding = new Padding(6, 2, 6, 2),
                    Margin = new Padding(2, 0, 2, 0)
                };
                btn.FlatAppearance.BorderColor = btnFore;
                btn.FlatAppearance.BorderSize = 1;
                btn.Click += (s, e) =>
                {
                    AddChip(chipPanel, sug, isExclude);
                    MarkDirtyAndRebuild();
                };
                addRow.Controls.Add(btn);
            }
        }

        private void WireAddBox(TextBox addBox, FlowLayoutPanel chipPanel, bool isExclude = false)
        {
            // Embed the textbox inline inside the chip panel, styled to be invisible
            addBox.BorderStyle = BorderStyle.None;
            addBox.BackColor = isExclude ? Color.FromArgb(255, 248, 248) : Color.White;
            addBox.ForeColor = isExclude ? Color.FromArgb(160, 30, 30) : Color.FromArgb(30, 60, 120);
            addBox.Font = new Font("Segoe UI", 9f);
            addBox.Width = 140;
            addBox.Height = 20;
            addBox.Margin = new Padding(4, 3, 4, 3);
            chipPanel.Controls.Add(addBox);

            // Clicking anywhere on the panel focuses the inline input
            chipPanel.Click += (s, e) => addBox.Focus();

            addBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(addBox.Text))
                {
                    AddChip(chipPanel, addBox.Text.Trim(), isExclude);
                    addBox.Clear();
                    e.SuppressKeyPress = true;
                    MarkDirtyAndRebuild();
                }
            };
        }

        private void WireAiSuggestions()
        {
            WireAiSuggestionRow("Tech Stack", flpStackAddRow, flpStack, txtAddStack, false);
            WireAiSuggestionRow("Role", flpRolesAddRow, flpRoles, txtAddRole, false);
            WireAiSuggestionRow("Visa", flpVisaAddRow, flpVisa, txtAddVisa, false);
            WireAiSuggestionRow("Remote", flpRemoteAddRow, flpRemote, txtAddRemote, false);
            WireAiSuggestionRow("Timezone", flpTimezoneAddRow, flpTimezone, txtAddTimezone, false);
            WireAiSuggestionRow("Exclude Terms", flpExcludeAddRow, flpExclude, txtAddExclude, true);
        }

        private void WireAiSuggestionRow(string categoryName, FlowLayoutPanel addRow, FlowLayoutPanel chipPanel,
                                         TextBox addBox, bool isExclude)
        {
            FlowLayoutPanel aiSuggPanel = new FlowLayoutPanel
            {
                Width = 880,
                Height = 30,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Visible = false,
                Tag = categoryName,
                Margin = new Padding(3, 0, 3, 8)
            };
            _aiSuggestionPanels.Add(aiSuggPanel);

            int addRowIndex = flpEditor.Controls.GetChildIndex(addRow);
            flpEditor.Controls.Add(aiSuggPanel);
            flpEditor.Controls.SetChildIndex(aiSuggPanel, addRowIndex + 1);

            addBox.Enter += (s, e) => HideOtherAiSuggestionRows(aiSuggPanel);
            chipPanel.Click += (s, e) => HideOtherAiSuggestionRows(aiSuggPanel);

            addBox.TextChanged += (s, e) =>
            {
                if (_suppressSuggestionTextChanged)
                    return;

                HideOtherAiSuggestionRows(aiSuggPanel);
                _activeSuggPanel = aiSuggPanel;
                _activeChipPanel = chipPanel;
                _activeAddBox = addBox;
                _activeSuggCategory = categoryName;
                _activeSuggIsExclude = isExclude;
                _suggestionRequestVersion++;
                _suggestionDebounce.Stop();

                if (string.IsNullOrWhiteSpace(addBox.Text))
                {
                    HideAiSuggestionPanel(aiSuggPanel);
                    return;
                }

                _suggestionDebounce.Start();
            };
        }

        private async void SuggestionDebounce_Tick(object sender, EventArgs e)
        {
            _suggestionDebounce.Stop();
            if (_isLoading) return;
            if (_provider == null || _activeSuggPanel == null || _activeChipPanel == null || _activeAddBox == null)
                return;

            FlowLayoutPanel suggestionPanel = _activeSuggPanel;
            FlowLayoutPanel chipPanel = _activeChipPanel;
            TextBox addBox = _activeAddBox;
            string category = _activeSuggCategory;
            bool isExclude = _activeSuggIsExclude;
            int requestVersion = _suggestionRequestVersion;
            List<string> existing = GetChips(chipPanel);
            string partial = addBox.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(partial))
            {
                HideAiSuggestionPanel(suggestionPanel);
                return;
            }

            try
            {
                QuerySuggestionService service = new QuerySuggestionService(_provider, _promptLoader);
                List<string> suggestions = await service.SuggestAsync(category, existing, partial);

                if (requestVersion == _suggestionRequestVersion &&
                    suggestionPanel == _activeSuggPanel &&
                    chipPanel == _activeChipPanel &&
                    addBox == _activeAddBox)
                {
                    ShowAiSuggestions(suggestionPanel, chipPanel, addBox, isExclude, suggestions);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warning("AI", "QuerySuggestions", "Suggestion fetch failed.", ex);
            }
        }

        private void ShowAiSuggestions(FlowLayoutPanel suggestionPanel, FlowLayoutPanel chipPanel,
                                        TextBox addBox, bool isExclude, List<string> suggestions)
        {
            suggestionPanel.Controls.Clear();
            if (suggestions == null || suggestions.Count == 0)
            {
                suggestionPanel.Visible = false;
                return;
            }

            List<string> existing = GetChips(chipPanel);
            List<string> filtered = suggestions
                .Where(s => !existing.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)))
                .Take(5)
                .ToList();

            if (filtered.Count == 0)
            {
                suggestionPanel.Visible = false;
                return;
            }

            Label prefix = new Label
            {
                Text = "AI:",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(155, 100, 20),
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(2, 5, 6, 0)
            };
            suggestionPanel.Controls.Add(prefix);

            Button cancel = new Button
            {
                Text = "x",
                AutoSize = false,
                Width = 26,
                Height = 24,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(255, 246, 220),
                ForeColor = Color.FromArgb(155, 100, 20),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 8, 0)
            };
            cancel.FlatAppearance.BorderColor = Color.FromArgb(215, 150, 45);
            cancel.FlatAppearance.BorderSize = 1;
            cancel.Click += (s, e) => HideAiSuggestionPanel(suggestionPanel);
            suggestionPanel.Controls.Add(cancel);

            foreach (string suggestion in filtered)
            {
                string term = suggestion;
                Button button = new Button
                {
                    Text = term,
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(255, 246, 220),
                    ForeColor = Color.FromArgb(155, 100, 20),
                    Font = new Font("Segoe UI", 8.5f),
                    Cursor = Cursors.Hand,
                    Height = 26,
                    Padding = new Padding(6, 2, 6, 2),
                    Margin = new Padding(2, 0, 2, 0)
                };
                button.FlatAppearance.BorderColor = Color.FromArgb(215, 150, 45);
                button.FlatAppearance.BorderSize = 1;
                button.Click += (s, e) =>
                {
                    AddChip(chipPanel, term, isExclude);
                    ClearSuggestionInput(addBox);
                    HideAiSuggestionPanel(suggestionPanel);
                    MarkDirtyAndRebuild();
                };
                suggestionPanel.Controls.Add(button);
            }

            suggestionPanel.Visible = true;
        }

        private void HideOtherAiSuggestionRows(FlowLayoutPanel activePanel)
        {
            if (_aiSuggestionPanels == null)
                return;

            foreach (FlowLayoutPanel panel in _aiSuggestionPanels)
            {
                if (panel != activePanel)
                    HideAiSuggestionPanel(panel);
            }
        }

        private void HideAiSuggestionPanel(FlowLayoutPanel suggestionPanel)
        {
            if (suggestionPanel == null)
                return;

            suggestionPanel.Controls.Clear();
            suggestionPanel.Visible = false;
        }

        private void ClearSuggestionInput(TextBox addBox)
        {
            if (addBox == null)
                return;

            _suppressSuggestionTextChanged = true;
            try
            {
                addBox.Clear();
            }
            finally
            {
                _suppressSuggestionTextChanged = false;
            }
        }

        // -------------------------------------------------------------------
        // Designer event handlers
        // -------------------------------------------------------------------

        private void lstProfiles_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            SearchProfile profile = (SearchProfile)lstProfiles.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            e.Graphics.FillRectangle(
                new SolidBrush(selected ? Color.FromArgb(37, 99, 235) : Color.White),
                e.Bounds);

            e.Graphics.DrawString(
                profile.Name,
                new Font("Segoe UI", 9.5f),
                new SolidBrush(selected ? Color.White : Color.FromArgb(30, 30, 50)),
                e.Bounds.X + 10,
                e.Bounds.Y + 6);
        }

        private void lstProfiles_SelectedIndexChanged(object sender, EventArgs e)
        {
            SearchProfile profile = lstProfiles.SelectedItem as SearchProfile;
            if (profile == null) return;

            if (_isDirty)
            {
                DialogResult r = MessageBox.Show(
                    "You have unsaved changes. Discard them?",
                    "Unsaved Changes",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (r == DialogResult.No)
                {
                    lstProfiles.SelectedIndexChanged -= lstProfiles_SelectedIndexChanged;
                    lstProfiles.SelectedItem = _workingProfile;
                    lstProfiles.SelectedIndexChanged += lstProfiles_SelectedIndexChanged;
                    return;
                }
            }

            LoadProfileIntoUi(profile);
        }

        private void txtProfileName_TextChanged(object sender, EventArgs e)
        {
            MarkDirtyAndRebuild();
        }

        private void cboSeniority_SelectedIndexChanged(object sender, EventArgs e)
        {
            MarkDirtyAndRebuild();
        }

        private void clbAtsGroups_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (_isLoading || _suppressAtsGroupChecks)
                return;

            if (IsHandleCreated)
                BeginInvoke((MethodInvoker)(() =>
                {
                    SyncAtsRangeButtons();
                    MarkDirtyAndRebuild();
                }));
        }

        private void btnNewProfile_Click(object sender, EventArgs e)
        {
            SearchProfile fresh = new SearchProfile { Name = "New Profile" };
            LoadProfileIntoUi(fresh);
            lstProfiles.ClearSelected();
            txtProfileName.Focus();
            txtProfileName.SelectAll();
        }

        private void btnSaveProfile_Click(object sender, EventArgs e)
        {
            SearchProfile profile = ReadProfileFromUi();

            if (string.IsNullOrWhiteSpace(profile.Name))
            {
                MessageBox.Show("Please give the profile a name.", "Validation",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtProfileName.Focus();
                return;
            }

            _store.Save(profile);
            _workingProfile = profile;
            _isDirty = false;

            PopulateProfileList();

            for (int i = 0; i < lstProfiles.Items.Count; i++)
            {
                if (((SearchProfile)lstProfiles.Items[i]).Id == profile.Id)
                {
                    lstProfiles.SelectedIndex = i;
                    break;
                }
            }
        }

        private void btnDeleteProfile_Click(object sender, EventArgs e)
        {
            SearchProfile profile = lstProfiles.SelectedItem as SearchProfile;
            if (profile == null) return;

            DialogResult r = MessageBox.Show(
                "Delete \"" + profile.Name + "\"?",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (r != DialogResult.Yes) return;

            _store.Delete(profile.Id);
            PopulateProfileList();
            if (lstProfiles.Items.Count > 0)
                lstProfiles.SelectedIndex = 0;
        }

        private void btnOpenInGoogle_Click(object sender, EventArgs e)
        {
            if (_lastQueryResult == null || string.IsNullOrWhiteSpace(_lastQueryResult.GoogleSearchUrl))
                return;

            string edgeProfile = _config.OpenCli.EdgeProfileDirectory;
            try
            {
                Process.Start(BrowserLauncher.CreateStartInfo(_lastQueryResult.GoogleSearchUrl, edgeProfile));
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (string.IsNullOrWhiteSpace(edgeProfile))
                    throw;

                // Edge could not be started with the configured profile; use the default browser instead.
                AppLog.Warning("Browser", "OpenInGoogle", "Could not start Edge with the configured profile.", ex);
                Process.Start(BrowserLauncher.CreateStartInfo(_lastQueryResult.GoogleSearchUrl, null));
            }
        }

        private void btnCopyQuery_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtQueryPreview.Text)) return;

            Clipboard.SetText(txtQueryPreview.Text);
            btnCopyQuery.Text = "Copied!";

            Timer timer = new Timer { Interval = 1500 };
            timer.Tick += (s2, e2) =>
            {
                btnCopyQuery.Text = "Copy";
                timer.Stop();
            };
            timer.Start();
        }

        private void btnCopyFrom_Click(object sender, EventArgs e)
        {
            try
            {
                List<SearchProfile> sources = _store.GetAll()
                    .Where(p => p.Id != _workingProfile.Id)
                    .ToList();

                if (sources.Count == 0)
                {
                    MessageBox.Show("There are no other saved profiles to copy chips from.", "Copy From",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                CopyChipsDialogResult choice = ShowCopyChipsDialog(sources);
                if (choice == null)
                    return;

                // Copy into the editor rather than the store so the change goes
                // through the usual dirty / Save workflow.
                SearchProfile profile = ReadProfileFromUi();
                ChipCopyResult result = ProfileChipCopier.CopyChips(choice.Source, profile, choice.Categories, choice.Replace);
                if (!result.HasChanges)
                    return;

                LoadProfileIntoUi(profile);
                _isDirty = true;
                RebuildQuery();
            }
            catch (Exception ex)
            {
                AppLog.Error("Profiles", "CopyChips", "Could not copy chips.", ex);
                MessageBox.Show("Could not copy chips.\r\n\r\n" + ex.Message, "Copy From",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnMyDetails_Click(object sender, EventArgs e)
        {
            ApplicantProfile current;
            try
            {
                current = _applicantStore.Load();
            }
            catch (Exception ex)
            {
                // Exception type only: messages can quote the details file.
                AppLog.Error("Applicant", "Load", "Could not load applicant details (" + ex.GetType().Name + ").");
                MessageBox.Show(ex.Message, "My Details", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            ApplicantProfile updated = ShowMyDetailsDialog(current);
            if (updated == null)
                return;

            try
            {
                _applicantStore.Save(updated);
            }
            catch (Exception ex)
            {
                AppLog.Error("Applicant", "Save", "Could not save applicant details (" + ex.GetType().Name + ").");
                MessageBox.Show("Could not save your details.\r\n\r\n" + ex.Message, "My Details",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnChooseTabs_Click(object sender, EventArgs e)
        {
            if (_provider == null)
            {
                AppLog.Warning("ApplyAssist", "ChooseTabs", "Skipped: AI provider is unavailable.");
                MessageBox.Show("AI provider is unavailable. Check your provider settings and API key.", ChooseTabsTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ApplicantProfile applicant;
            try
            {
                applicant = _applicantStore.Load();
            }
            catch (Exception ex)
            {
                AppLog.Error("Applicant", "Load", "Could not load applicant details (" + ex.GetType().Name + ").");
                MessageBox.Show(ex.Message, ChooseTabsTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<string> missing = ApplicantProfileValidator.GetMissingForApplying(applicant);
            if (missing.Count > 0)
            {
                DialogResult openDetails = MessageBox.Show(
                    "Add your " + string.Join(", ", missing) + " in My Details before filling an application.\r\n\r\nOpen My Details now?",
                    ChooseTabsTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (openDetails == DialogResult.Yes)
                    btnMyDetails_Click(sender, EventArgs.Empty);
                return;
            }

            OpenCliBrowserAutomation browser;
            try
            {
                browser = OpenCliBrowserAutomation.Create(_config.OpenCli);
            }
            catch (OpenCliException ex)
            {
                AppLog.Warning("ApplyAssist", "ChooseTabs", "OpenCLI unavailable. Code: " + ex.Code + ".");
                MessageBox.Show(ex.Message, ChooseTabsTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ShowChooseTabsPane(applicant, browser);
        }

        private string DescribeDefaultModel(ILlmProvider provider)
        {
            return _config.Ai.DefaultTier + " · " + provider.ModelId;
        }

        private string DescribeProvider(ILlmProvider provider)
        {
            return provider.ProviderName + " / " + _config.Ai.DefaultTier + " / " + provider.ModelId;
        }

        private async void btnDescribeRole_Click(object sender, EventArgs e)
        {
            if (_provider == null)
            {
                AppLog.Warning("AI", "DescribeRole", "Skipped: AI provider is unavailable.");
                MessageBox.Show("AI provider is unavailable. Check your provider settings and API key.", "Describe Role",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DescribeRoleDialogResult dialogResult = ShowRoleDescriptionDialog();
            if (dialogResult == null || string.IsNullOrWhiteSpace(dialogResult.Description))
                return;

            Button button = sender as Button;
            if (button != null)
                button.Enabled = false;

            Cursor previousCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;

            Stopwatch stopwatch = Stopwatch.StartNew();
            AppLog.Info("AI", "DescribeRole", "Started. Provider: " + DescribeProvider(_provider));

            try
            {
                NlProfileBuilderService service = new NlProfileBuilderService(_provider, _promptLoader);
                QueryProfileResult result = await service.BuildAsync(dialogResult.Description);
                ApplyQueryProfileResult(result, dialogResult.SaveAsNewProfile);
                AppLog.Info("AI", "DescribeRole", "Completed in " + stopwatch.ElapsedMilliseconds + " ms.");
            }
            catch (Exception ex)
            {
                AppLog.Error("AI", "DescribeRole", "Failed after " + stopwatch.ElapsedMilliseconds + " ms.", ex);
                MessageBox.Show("Could not build a profile from that description.\r\n\r\n" + ex.Message,
                    "Describe Role", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = previousCursor;
                if (button != null)
                    button.Enabled = true;
            }
        }

        private async void btnBulkDescribe_Click(object sender, EventArgs e)
        {
            if (_provider == null)
            {
                AppLog.Warning("AI", "BulkDescribe", "Skipped: AI provider is unavailable.");
                MessageBox.Show("AI provider is unavailable. Check your provider settings and API key.", "Bulk Describe",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string raw = ShowBulkDescribeInputDialog();
            if (string.IsNullOrWhiteSpace(raw))
                return;

            List<string> descriptions = raw
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .ToList();

            if (descriptions.Count == 0)
                return;

            Button button = sender as Button;
            if (button != null)
                button.Enabled = false;

            Cursor previousCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;

            Stopwatch stopwatch = Stopwatch.StartNew();
            AppLog.Info("AI", "BulkDescribe", "Started. Items: " + descriptions.Count + ". Provider: " + DescribeProvider(_provider));

            try
            {
                BatchProfileBuilderService service = new BatchProfileBuilderService(_provider, _promptLoader, _config);
                List<BatchProfileResult> results = await service.BuildBatchAsync(descriptions);
                AppLog.Info("AI", "BulkDescribe", "Completed in " + stopwatch.ElapsedMilliseconds + " ms. Items: "
                    + results.Count + ", failed: " + results.Count(r => r.IsError));
                ShowBatchResultsDialog(results);
            }
            catch (Exception ex)
            {
                AppLog.Error("AI", "BulkDescribe", "Failed after " + stopwatch.ElapsedMilliseconds + " ms.", ex);
                MessageBox.Show("Could not build profiles from those descriptions.\r\n\r\n" + ex.Message,
                    "Bulk Describe", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor.Current = previousCursor;
                if (button != null && !button.IsDisposed)
                    button.Enabled = true;
            }
        }

        private async void btnReviewQuery_Click(object sender, EventArgs e)
        {
            if (_provider == null)
            {
                AppLog.Warning("AI", "ReviewQuery", "Skipped: AI provider is unavailable.");
                MessageBox.Show("AI provider is unavailable. Check your provider settings and API key.",
                    "Review Query", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_lastQueryResult == null || string.IsNullOrWhiteSpace(_lastQueryResult.RawQuery))
                return;

            _btnReviewQuery.Enabled = false;
            Cursor previousCursor = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;

            Stopwatch stopwatch = Stopwatch.StartNew();
            AppLog.Info("AI", "ReviewQuery", "Started. Provider: " + DescribeProvider(_provider));

            try
            {
                QueryReviewService service = new QueryReviewService(_provider, _promptLoader);
                QueryReviewResult result = await service.ReviewAsync(_lastQueryResult.RawQuery);
                if (result == null || result.Failed)
                    AppLog.Error("AI", "ReviewQuery", "Failed after " + stopwatch.ElapsedMilliseconds + " ms.");
                else
                    AppLog.Info("AI", "ReviewQuery", "Completed in " + stopwatch.ElapsedMilliseconds + " ms. Issues: "
                        + (result.Issues == null ? 0 : result.Issues.Count));
                ShowReviewResult(result);
            }
            catch (Exception ex)
            {
                AppLog.Error("AI", "ReviewQuery", "Failed after " + stopwatch.ElapsedMilliseconds + " ms.", ex);
                ShowReviewResult(new QueryReviewResult
                {
                    Failed = true,
                    ErrorMessage = ex.Message
                });
            }
            finally
            {
                Cursor.Current = previousCursor;
                _btnReviewQuery.Enabled = true;
            }
        }

        private void ShowReviewResult(QueryReviewResult result)
        {
            if (_pnlReviewResult == null)
                return;

            _pnlReviewResult.Controls.Clear();
            QueryReviewResult review = result ?? new QueryReviewResult
            {
                Failed = true,
                ErrorMessage = "No review result was returned."
            };
            List<string> issues = review.Issues ?? new List<string>();
            List<string> suggestions = review.Suggestions ?? new List<string>();
            bool hasFailure = review.Failed;
            bool hasIssues = issues.Count > 0;
            int listItems = (hasFailure ? 1 : hasIssues ? issues.Count : 1) + suggestions.Count;
            int expandedHeight = Math.Min(122, Math.Max(58, 42 + (listItems * 22)));

            _pnlReviewResult.BackColor = hasFailure || hasIssues
                ? Color.FromArgb(45, 38, 18)
                : Color.FromArgb(18, 45, 30);

            Panel header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = _pnlReviewResult.BackColor
            };

            Label title = new Label
            {
                Dock = DockStyle.Fill,
                Text = hasFailure
                    ? "Query review failed"
                    : hasIssues ? "Query review found " + issues.Count + " issue(s)" : "Query review passed",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = hasFailure || hasIssues ? Color.FromArgb(245, 190, 85) : Color.FromArgb(120, 220, 150),
                TextAlign = ContentAlignment.MiddleLeft
            };

            Button close = CreateReviewPanelButton("x");
            close.Click += (s, e) => HideReviewResult();

            Button minimize = CreateReviewPanelButton("-");
            minimize.Click += (s, e) =>
            {
                bool collapse = minimize.Text == "-";
                minimize.Text = collapse ? "+" : "-";
                _pnlReviewResult.Height = collapse ? 32 : expandedHeight;
                foreach (Control control in _pnlReviewResult.Controls)
                {
                    if (control.Tag is string tag && tag == "ReviewBody")
                        control.Visible = !collapse;
                }
            };

            header.Controls.Add(title);
            header.Controls.Add(close);
            header.Controls.Add(minimize);

            FlowLayoutPanel list = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = _pnlReviewResult.BackColor,
                Tag = "ReviewBody"
            };

            if (hasFailure)
            {
                string errorMessage = string.IsNullOrWhiteSpace(review.ErrorMessage)
                    ? "The query review could not be completed."
                    : review.ErrorMessage;
                list.Controls.Add(CreateReviewLabel("Error: " + errorMessage, Color.FromArgb(245, 190, 85), FontStyle.Bold));
            }
            else if (!hasIssues)
            {
                list.Controls.Add(CreateReviewLabel("Query looks good", Color.FromArgb(120, 220, 150), FontStyle.Bold));
            }
            else
            {
                foreach (string issue in issues)
                    list.Controls.Add(CreateReviewLabel("Issue: " + issue, Color.FromArgb(245, 190, 85), FontStyle.Bold));
            }

            foreach (string suggestion in suggestions)
                list.Controls.Add(CreateReviewLabel("Suggestion: " + suggestion, Color.FromArgb(220, 200, 150), FontStyle.Regular));

            _pnlReviewResult.Height = expandedHeight;
            _pnlReviewResult.Controls.Add(list);
            _pnlReviewResult.Controls.Add(header);
            header.BringToFront();
            _pnlReviewResult.Visible = true;
        }

        private static Button CreateReviewPanelButton(string text)
        {
            Button button = new Button
            {
                Dock = DockStyle.Right,
                Text = text,
                Width = 28,
                Height = 24,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(35, 35, 50),
                ForeColor = Color.FromArgb(230, 230, 240),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 2, 0, 2)
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 105);
            button.FlatAppearance.BorderSize = 1;
            return button;
        }

        private static Label CreateReviewLabel(string text, Color foreColor, FontStyle fontStyle)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                Width = 1200,
                Height = 20,
                Font = new Font("Segoe UI", 8.5f, fontStyle),
                ForeColor = foreColor,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = new Padding(0, 0, 0, 2)
            };
        }

        private void HideReviewResult()
        {
            if (_pnlReviewResult != null)
                _pnlReviewResult.Visible = false;
        }

        // -------------------------------------------------------------------
        // Profile list
        // -------------------------------------------------------------------

        private void PopulateProfileList()
        {
            lstProfiles.Items.Clear();
            foreach (SearchProfile p in _store.GetAll())
                lstProfiles.Items.Add(p);
        }

        // -------------------------------------------------------------------
        // Load profile into UI
        // -------------------------------------------------------------------

        private void LoadProfileIntoUi(SearchProfile profile)
        {
            _workingProfile = profile;  
            _isLoading = true;

            txtProfileName.Text = profile.Name;

            int idx = cboSeniority.Items.IndexOf(profile.Seniority);
            cboSeniority.SelectedIndex = idx >= 0 ? idx : 0;

            for (int i = 0; i < clbAtsGroups.Items.Count; i++)
            {
                AtsSourceGroup group = (AtsSourceGroup)clbAtsGroups.Items[i];
                clbAtsGroups.SetItemChecked(i, profile.SourceGroupIds.Contains(group.Id));
            }

            ClearChips(flpStack);
            foreach (string k in profile.StackKeywords ?? Enumerable.Empty<string>()) AddChip(flpStack, k);

            ClearChips(flpRoles);
            foreach (string k in profile.RoleKeywords ?? Enumerable.Empty<string>()) AddChip(flpRoles, k);

            ClearChips(flpLocations);
            foreach (string k in profile.LocationFilters ?? Enumerable.Empty<string>()) AddChip(flpLocations, k);

            ClearChips(flpVisa);
            foreach (string k in profile.VisaFilters ?? Enumerable.Empty<string>()) AddChip(flpVisa, k);

            ClearChips(flpRemote);
            foreach (string k in profile.RemoteFilters ?? Enumerable.Empty<string>()) AddChip(flpRemote, k);

            ClearChips(flpTimezone);
            foreach (string k in profile.TimezoneFilters ?? Enumerable.Empty<string>()) AddChip(flpTimezone, k);

            ClearChips(flpExclude);
            foreach (string k in profile.ExcludeKeywords ?? Enumerable.Empty<string>()) AddChip(flpExclude, k, isExclude: true);
            _isLoading = false;
            _isDirty = false;
            SyncAtsRangeButtons();
            RebuildQuery();
        }

        private void ApplyQueryProfileResult(QueryProfileResult result, bool saveAsNewProfile)
        {
            if (result == null) throw new ArgumentNullException("result");

            SearchProfile profile = ReadProfileFromUi();
            if (saveAsNewProfile)
            {
                DateTime now = DateTime.UtcNow;
                profile.Id = 0;
                profile.CreatedAt = now;
                profile.UpdatedAt = now;
                profile.Name = BuildAiProfileName(result);
            }

            if (!string.IsNullOrWhiteSpace(result.Seniority))
                profile.Seniority = result.Seniority;

            profile.RoleKeywords = ProfileChipCopier.NormalizeTerms(result.Roles);

            profile.StackKeywords = ProfileChipCopier.NormalizeTerms(result.TechStack);
            profile.LocationFilters = ProfileChipCopier.NormalizeTerms(result.Locations);
            profile.VisaFilters = ProfileChipCopier.NormalizeTerms(result.VisaTerms);
            profile.RemoteFilters = ProfileChipCopier.NormalizeTerms(result.RemoteTerms);
            profile.TimezoneFilters = ProfileChipCopier.NormalizeTerms(result.TimezoneTerms);
            profile.ExcludeKeywords = ProfileChipCopier.NormalizeTerms(result.ExcludeTerms);

            if (saveAsNewProfile)
            {
                SearchProfile saved = _store.Save(profile);
                _workingProfile = saved;
                _isDirty = false;
                PopulateProfileList();
                SelectProfile(saved.Id);
                return;
            }

            LoadProfileIntoUi(profile);
            _isDirty = true;
            RebuildQuery();
        }

        // -------------------------------------------------------------------
        // Read UI -> SearchProfile
        // -------------------------------------------------------------------

        private SearchProfile ReadProfileFromUi()
        {
            return new SearchProfile
            {
                Id = _workingProfile.Id,
                CreatedAt = _workingProfile.CreatedAt,
                Name = txtProfileName.Text.Trim(),
                Seniority = cboSeniority.SelectedItem != null
                                    ? cboSeniority.SelectedItem.ToString()
                                    : "Any",
                StackKeywords = GetChips(flpStack),
                RoleKeywords = GetChips(flpRoles),
                LocationFilters = GetChips(flpLocations),
                VisaFilters = GetChips(flpVisa),
                RemoteFilters = GetChips(flpRemote),
                TimezoneFilters = GetChips(flpTimezone),
                ExcludeKeywords = GetChips(flpExclude),
                SourceGroupIds = clbAtsGroups.CheckedItems
                                     .OfType<AtsSourceGroup>()
                                     .Select(g => g.Id)
                                     .ToList()
            };
        }

        // -------------------------------------------------------------------
        // Query rebuild
        // -------------------------------------------------------------------

        private void RebuildQuery()
        {
            HideReviewResult();

            try
            {
                QueryResult result = _queryBuilder.Build(ReadProfileFromUi());
                txtQueryPreview.Text = result.RawQuery;
                _lastQueryResult = result;
                btnOpenInGoogle.Enabled = !string.IsNullOrWhiteSpace(result.GoogleSearchUrl);
            }
            catch (Exception ex)
            {
                txtQueryPreview.Text = "[Error building query: " + ex.Message + "]";
                btnOpenInGoogle.Enabled = false;
            }
        }

        private void MarkDirtyAndRebuild()
        {
            if (_isLoading) return;
            _isDirty = true;
            RebuildQuery();
        }

        // -------------------------------------------------------------------
        // Chip helpers
        // -------------------------------------------------------------------

        /// <summary>
        /// Adds a "clear all" control to the right-hand end of a section header.
        /// It hosts on the header rather than in the chip panel itself so the
        /// flow layout cannot push it out of the corner as chips wrap.
        /// </summary>
        private void AddClearAllButton(Label header, FlowLayoutPanel chipPanel)
        {
            Color idle = header.ForeColor;
            Color hover = Color.FromArgb(220, 50, 50);

            Label clear = new Label
            {
                Text = "✕ Clear all",
                AutoSize = true,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                ForeColor = idle,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Visible = false
            };

            header.Controls.Add(clear);
            clear.Left = header.Width - clear.PreferredWidth - 4;
            clear.Top = header.Height - clear.PreferredHeight - 2;

            clear.MouseEnter += (s, e) => clear.ForeColor = hover;
            clear.MouseLeave += (s, e) => clear.ForeColor = idle;
            clear.Click += (s, e) =>
            {
                if (GetChips(chipPanel).Count == 0)
                    return;

                ClearChips(chipPanel);
                MarkDirtyAndRebuild();
            };

            // Only offer the control when there is something to clear. Driven by
            // the panel's own events so every add/remove path stays in sync.
            ControlEventHandler syncVisibility =
                (s, e) => clear.Visible = GetChips(chipPanel).Count > 0;
            chipPanel.ControlAdded += syncVisibility;
            chipPanel.ControlRemoved += syncVisibility;
        }

        private void AddChip(FlowLayoutPanel panel, string term, bool isExclude = false)
        {
            foreach (Control c in panel.Controls)
                if (c.Tag is string t && string.Equals(t, term, StringComparison.OrdinalIgnoreCase))
                    return;

            int chipWidth = TextRenderer.MeasureText(term, new Font("Segoe UI", 9f)).Width + 38;

            Color chipBack = isExclude ? Color.FromArgb(255, 228, 228) : Color.FromArgb(235, 240, 255);
            Color chipFore = isExclude ? Color.FromArgb(160, 30, 30)   : Color.FromArgb(30, 60, 120);

            Panel chip = new Panel
            {
                Height = 26,
                Width = chipWidth,
                BackColor = chipBack,
                Margin = new Padding(2),
                Tag = term
            };

            Label lbl = new Label
            {
                Text = term,
                AutoSize = false,
                Width = chipWidth - 22,
                Height = 26,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9f),
                ForeColor = chipFore,
                Location = new Point(6, 0)
            };

            Label close = new Label
            {
                Text = "x",
                AutoSize = false,
                Width = 18,
                Height = 26,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(150, 150, 170),
                Cursor = Cursors.Hand,
                Location = new Point(chipWidth - 20, 0)
            };

            Panel chipRef = chip;
            close.Click += (s, e) => { panel.Controls.Remove(chipRef); MarkDirtyAndRebuild(); };
            close.MouseEnter += (s, e) => close.ForeColor = Color.FromArgb(220, 50, 50);
            close.MouseLeave += (s, e) => close.ForeColor = Color.FromArgb(150, 150, 170);

            chip.Controls.Add(lbl);
            chip.Controls.Add(close);
            panel.Controls.Add(chip);

            // Keep inline TextBox last so it always appears after all chips
            TextBox inlineBox = panel.Controls.OfType<TextBox>().FirstOrDefault();
            if (inlineBox != null)
                panel.Controls.SetChildIndex(inlineBox, panel.Controls.Count - 1);
        }

        private static List<string> GetChips(FlowLayoutPanel panel)
        {
            List<string> result = new List<string>();
            foreach (Control c in panel.Controls)
                if (c is Panel && c.Tag is string t)
                    result.Add(t);
            return result;
        }

        private void ClearChips(FlowLayoutPanel panel)
        {
            List<Control> toRemove = panel.Controls.OfType<Panel>().Cast<Control>().ToList();
            foreach (Control c in toRemove)
                panel.Controls.Remove(c);
        }

        /// <summary>
        /// Right-click menu on a chip panel for copying its chips to the clipboard
        /// (one per line) and pasting a list back in.
        /// </summary>
        private void AddChipClipboardMenu(FlowLayoutPanel chipPanel, bool isExclude = false)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem copy = new ToolStripMenuItem("Copy chips");
            ToolStripMenuItem paste = new ToolStripMenuItem("Paste chips");

            copy.Click += (s, e) =>
            {
                List<string> chips = GetChips(chipPanel);
                if (chips.Count > 0)
                    Clipboard.SetText(string.Join(Environment.NewLine, chips));
            };

            paste.Click += (s, e) =>
            {
                List<string> terms = ProfileChipCopier.ParsePastedTerms(Clipboard.GetText());
                int before = GetChips(chipPanel).Count;
                foreach (string term in terms)
                    AddChip(chipPanel, term, isExclude);

                if (GetChips(chipPanel).Count != before)
                    MarkDirtyAndRebuild();
            };

            menu.Opening += (s, e) =>
            {
                copy.Enabled = GetChips(chipPanel).Count > 0;
                paste.Enabled = Clipboard.ContainsText();
            };

            menu.Items.Add(copy);
            menu.Items.Add(paste);
            chipPanel.ContextMenuStrip = menu;
        }

        private static string BuildAiProfileName(QueryProfileResult result)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(result.Seniority) &&
                !string.Equals(result.Seniority, "Any", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(result.Seniority.Trim());
            }

            List<string> roles = ProfileChipCopier.NormalizeTerms(result.Roles);
            if (roles.Count > 0)
                parts.Add(roles[0]);

            string name = parts.Count > 0 ? string.Join(" ", parts) : "AI Profile";
            return name + " (AI)";
        }

        private void SelectProfile(int profileId)
        {
            for (int i = 0; i < lstProfiles.Items.Count; i++)
            {
                SearchProfile profile = lstProfiles.Items[i] as SearchProfile;
                if (profile != null && profile.Id == profileId)
                {
                    lstProfiles.SelectedIndex = i;
                    return;
                }
            }
        }

        private static string ShowBulkDescribeInputDialog()
        {
            using (Form dialog = new Form())
            using (Label lblPrompt = new Label())
            using (TextBox txtDescriptions = new TextBox())
            using (Button btnOk = new Button())
            using (Button btnCancel = new Button())
            {
                dialog.Text = "Bulk Describe";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ClientSize = new Size(520, 340);

                lblPrompt.Text = "Enter one role description per line:";
                lblPrompt.AutoSize = true;
                lblPrompt.Font = new Font("Segoe UI", 9f);
                lblPrompt.Location = new Point(12, 12);

                txtDescriptions.Multiline = true;
                txtDescriptions.ScrollBars = ScrollBars.Vertical;
                txtDescriptions.Font = new Font("Segoe UI", 10f);
                txtDescriptions.Location = new Point(12, 36);
                txtDescriptions.Size = new Size(496, 252);
                txtDescriptions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;

                btnOk.Text = "Build Profiles";
                btnOk.DialogResult = DialogResult.OK;
                btnOk.Size = new Size(112, 28);
                btnOk.Location = new Point(282, 304);
                btnOk.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Size = new Size(90, 28);
                btnCancel.Location = new Point(402, 304);
                btnCancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

                dialog.Controls.Add(lblPrompt);
                dialog.Controls.Add(txtDescriptions);
                dialog.Controls.Add(btnOk);
                dialog.Controls.Add(btnCancel);
                dialog.AcceptButton = btnOk;
                dialog.CancelButton = btnCancel;

                if (dialog.ShowDialog() != DialogResult.OK)
                    return null;

                string value = txtDescriptions.Text.Trim();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        private void ShowBatchResultsDialog(List<BatchProfileResult> results)
        {
            List<BatchProfileResult> batchResults = results ?? new List<BatchProfileResult>();
            using (Form dialog = new Form())
            using (Panel footer = new Panel())
            using (Label lblSummary = new Label())
            using (Button btnClose = new Button())
            using (Panel scrollArea = new Panel())
            using (FlowLayoutPanel rows = new FlowLayoutPanel())
            {
                int successCount = batchResults.Count(r => !r.IsError);
                int errorCount = batchResults.Count - successCount;

                dialog.Text = "Bulk Build Results - " + batchResults.Count + " description(s)";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(700, 560);
                dialog.MinimumSize = new Size(560, 340);
                dialog.FormBorderStyle = FormBorderStyle.Sizable;

                footer.Dock = DockStyle.Bottom;
                footer.Height = 44;
                footer.BackColor = Color.FromArgb(240, 242, 248);
                footer.Padding = new Padding(12, 0, 12, 0);

                lblSummary.Text = successCount + " built, " + errorCount + " failed";
                lblSummary.AutoSize = true;
                lblSummary.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                lblSummary.ForeColor = Color.FromArgb(90, 90, 110);
                lblSummary.Location = new Point(12, 14);

                btnClose.Text = "Close";
                btnClose.DialogResult = DialogResult.Cancel;
                btnClose.Size = new Size(90, 28);
                btnClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                btnClose.Location = new Point(footer.Width - 102, 8);
                btnClose.Left = dialog.ClientSize.Width - btnClose.Width - 24;

                footer.Resize += (s, e) =>
                {
                    btnClose.Left = footer.ClientSize.Width - btnClose.Width - 12;
                };

                scrollArea.Dock = DockStyle.Fill;
                scrollArea.AutoScroll = true;
                scrollArea.Padding = new Padding(8);
                scrollArea.BackColor = Color.White;

                rows.FlowDirection = FlowDirection.TopDown;
                rows.WrapContents = false;
                rows.AutoSize = true;
                rows.Width = 656;
                rows.Location = new Point(8, 8);

                foreach (BatchProfileResult result in batchResults)
                    rows.Controls.Add(CreateBatchResultRow(result));

                footer.Controls.Add(lblSummary);
                footer.Controls.Add(btnClose);
                scrollArea.Controls.Add(rows);
                dialog.Controls.Add(scrollArea);
                dialog.Controls.Add(footer);
                dialog.CancelButton = btnClose;

                dialog.ShowDialog(this);
            }
        }

        private Panel CreateBatchResultRow(BatchProfileResult result)
        {
            BatchProfileResult rowResult = result ?? new BatchProfileResult { IsError = true, ErrorMessage = "No result returned." };
            Panel row = new Panel
            {
                Width = 652,
                Height = 88,
                Margin = new Padding(0, 0, 0, 4),
                BackColor = rowResult.IsError ? Color.FromArgb(255, 248, 248) : Color.FromArgb(248, 250, 255)
            };

            row.Paint += (s, e) =>
            {
                Color border = rowResult.IsError ? Color.FromArgb(245, 190, 190) : Color.FromArgb(205, 214, 230);
                using (Pen pen = new Pen(border))
                    e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1);
            };

            string description = rowResult.Description ?? string.Empty;
            string desc = description.Length > 80 ? description.Substring(0, 80) + "..." : description;
            Label lblDescription = new Label
            {
                Text = desc,
                AutoSize = false,
                Width = 472,
                Height = 22,
                Location = new Point(12, 10),
                Font = new Font("Segoe UI", 9f, FontStyle.Italic),
                ForeColor = Color.FromArgb(80, 80, 100),
                AutoEllipsis = true
            };

            Label lblProfile = new Label
            {
                AutoSize = false,
                Width = 472,
                Height = 42,
                Location = new Point(12, 36),
                Font = new Font("Segoe UI", 8.5f),
                AutoEllipsis = true
            };

            if (rowResult.IsError)
            {
                lblProfile.Text = "Error: " + rowResult.ErrorMessage;
                lblProfile.ForeColor = Color.FromArgb(175, 45, 45);
            }
            else
            {
                QueryProfileResult profile = rowResult.Profile ?? new QueryProfileResult();
                string roles = string.Join(" / ", ProfileChipCopier.NormalizeTerms(profile.Roles));
                lblProfile.Text = (profile.Seniority + " " + roles + " - " + string.Join(", ", profile.TechStack.Take(3))).Trim();
                lblProfile.ForeColor = Color.FromArgb(45, 80, 150);

                Button btnApply = CreateBatchActionButton("Apply", Color.FromArgb(65, 105, 190), new Point(498, 10), new Size(70, 26));
                btnApply.Click += (s, e) => ApplyQueryProfileResult(profile, false);

                Button btnSaveNew = CreateBatchActionButton("Save New", Color.FromArgb(55, 145, 90), new Point(498, 44), new Size(78, 26));
                btnSaveNew.Click += (s, e) => ApplyQueryProfileResult(profile, true);

                row.Controls.Add(btnApply);
                row.Controls.Add(btnSaveNew);
            }

            row.Controls.Add(lblDescription);
            row.Controls.Add(lblProfile);
            return row;
        }

        private static Button CreateBatchActionButton(string text, Color backColor, Point location, Size size)
        {
            Button button = new Button
            {
                Text = text,
                BackColor = backColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Location = location,
                Size = size,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private static DescribeRoleDialogResult ShowRoleDescriptionDialog()
        {
            using (Form dialog = new Form())
            using (TextBox txtDescription = new TextBox())
            using (CheckBox chkSaveAsNewProfile = new CheckBox())
            using (Button btnOk = new Button())
            using (Button btnCancel = new Button())
            {
                dialog.Text = "Describe Role";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ClientSize = new Size(520, 248);

                txtDescription.Multiline = true;
                txtDescription.ScrollBars = ScrollBars.Vertical;
                txtDescription.Font = new Font("Segoe UI", 10f);
                txtDescription.Location = new Point(12, 12);
                txtDescription.Size = new Size(496, 154);
                txtDescription.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;

                chkSaveAsNewProfile.Text = "Save query in a new profile";
                chkSaveAsNewProfile.Checked = true;
                chkSaveAsNewProfile.AutoSize = true;
                chkSaveAsNewProfile.Font = new Font("Segoe UI", 9f);
                chkSaveAsNewProfile.Location = new Point(12, 176);
                chkSaveAsNewProfile.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;

                btnOk.Text = "Build Profile";
                btnOk.DialogResult = DialogResult.OK;
                btnOk.Size = new Size(110, 28);
                btnOk.Location = new Point(282, 208);
                btnOk.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Size = new Size(90, 28);
                btnCancel.Location = new Point(402, 208);
                btnCancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;

                dialog.Controls.Add(txtDescription);
                dialog.Controls.Add(chkSaveAsNewProfile);
                dialog.Controls.Add(btnOk);
                dialog.Controls.Add(btnCancel);
                dialog.AcceptButton = btnOk;
                dialog.CancelButton = btnCancel;

                if (dialog.ShowDialog() != DialogResult.OK)
                    return null;

                return new DescribeRoleDialogResult
                {
                    Description = txtDescription.Text.Trim(),
                    SaveAsNewProfile = chkSaveAsNewProfile.Checked
                };
            }
        }

        private CopyChipsDialogResult ShowCopyChipsDialog(List<SearchProfile> sources)
        {
            var categories = new[]
            {
                new KeyValuePair<ChipCategory, string>(ChipCategory.Stack, "Tech Stack"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Role, "Roles"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Location, "Locations"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Visa, "Visa Filters"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Remote, "Remote / Hybrid"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Timezone, "Timezone"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Exclude, "Exclude Terms"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.SourceGroups, "ATS Sources"),
                new KeyValuePair<ChipCategory, string>(ChipCategory.Seniority, "Seniority")
            };

            using (Form dialog = new Form())
            {
                dialog.Text = "Copy Chips From Profile";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.Font = new Font("Segoe UI", 9f);

                Label lblSource = new Label { Text = "Copy chips from:", AutoSize = true, Location = new Point(12, 15) };
                ComboBox cboSource = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(130, 11),
                    Width = 278
                };
                cboSource.Items.AddRange(sources.Cast<object>().ToArray());

                Label lblCategories = new Label
                {
                    Text = "Categories",
                    AutoSize = true,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Location = new Point(12, 48)
                };
                Label lblPreviewHeader = new Label
                {
                    Text = "Preview",
                    AutoSize = true,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Location = new Point(240, 48)
                };

                dialog.Controls.Add(lblSource);
                dialog.Controls.Add(cboSource);
                dialog.Controls.Add(lblCategories);
                dialog.Controls.Add(lblPreviewHeader);

                List<CheckBox> checkBoxes = new List<CheckBox>();
                List<Label> previewLabels = new List<Label>();
                int y = 72;
                foreach (KeyValuePair<ChipCategory, string> category in categories)
                {
                    CheckBox chk = new CheckBox
                    {
                        Text = category.Value,
                        Tag = category.Key,
                        Checked = (ChipCategory.AllKeywords & category.Key) != 0,
                        Location = new Point(24, y),
                        Width = 200
                    };
                    Label preview = new Label
                    {
                        AutoSize = false,
                        Location = new Point(240, y + 4),
                        Size = new Size(168, 20),
                        ForeColor = Color.FromArgb(100, 100, 120)
                    };

                    checkBoxes.Add(chk);
                    previewLabels.Add(preview);
                    dialog.Controls.Add(chk);
                    dialog.Controls.Add(preview);
                    y += 24;
                }

                RadioButton rdoMerge = new RadioButton
                {
                    Text = "Merge - add chips, skip duplicates",
                    Checked = true,
                    AutoSize = true,
                    Location = new Point(12, y + 12)
                };
                RadioButton rdoReplace = new RadioButton
                {
                    Text = "Replace - clear each selected category first",
                    AutoSize = true,
                    Location = new Point(12, y + 36)
                };

                Button btnOk = new Button
                {
                    Text = "Copy Chips",
                    DialogResult = DialogResult.OK,
                    Size = new Size(100, 28),
                    Location = new Point(218, y + 72)
                };
                Button btnCancel = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Size = new Size(90, 28),
                    Location = new Point(326, y + 72)
                };

                dialog.Controls.Add(rdoMerge);
                dialog.Controls.Add(rdoReplace);
                dialog.Controls.Add(btnOk);
                dialog.Controls.Add(btnCancel);
                dialog.AcceptButton = btnOk;
                dialog.CancelButton = btnCancel;
                dialog.ClientSize = new Size(428, y + 112);

                Dictionary<int, SearchProfile> loadedSources = new Dictionary<int, SearchProfile>();
                Func<SearchProfile> selectedSource = () =>
                {
                    SearchProfile item = cboSource.SelectedItem as SearchProfile;
                    if (item == null)
                        return null;

                    SearchProfile loaded;
                    if (!loadedSources.TryGetValue(item.Id, out loaded))
                    {
                        loaded = _store.GetById(item.Id) ?? item;
                        loadedSources[item.Id] = loaded;
                    }
                    return loaded;
                };

                Func<ChipCategory> selectedCategories = () =>
                {
                    ChipCategory mask = ChipCategory.None;
                    foreach (CheckBox chk in checkBoxes)
                        if (chk.Checked)
                            mask |= (ChipCategory)chk.Tag;
                    return mask;
                };

                Action updatePreview = () =>
                {
                    SearchProfile source = selectedSource();
                    ChipCopyResult result = source == null
                        ? new ChipCopyResult()
                        : ProfileChipCopier.CopyChips(source, ReadProfileFromUi(), selectedCategories(), rdoReplace.Checked);

                    for (int i = 0; i < checkBoxes.Count; i++)
                    {
                        ChipCategory category = (ChipCategory)checkBoxes[i].Tag;
                        previewLabels[i].Text = checkBoxes[i].Checked && source != null
                            ? DescribeCopyPreview(category, source, result)
                            : string.Empty;
                    }

                    btnOk.Enabled = result.HasChanges;
                };

                cboSource.SelectedIndexChanged += (s, e) => updatePreview();
                rdoReplace.CheckedChanged += (s, e) => updatePreview();
                foreach (CheckBox chk in checkBoxes)
                    chk.CheckedChanged += (s, e) => updatePreview();

                cboSource.SelectedIndex = 0;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return null;

                return new CopyChipsDialogResult
                {
                    Source = selectedSource(),
                    Categories = selectedCategories(),
                    Replace = rdoReplace.Checked
                };
            }
        }

        private static string DescribeCopyPreview(ChipCategory category, SearchProfile source, ChipCopyResult result)
        {
            if (category == ChipCategory.Seniority)
                return result.GetAdded(category) > 0 ? "set to " + source.Seniority : "no change";

            int added = result.GetAdded(category);
            int removed = result.GetRemoved(category);
            if (added == 0 && removed == 0)
                return "no change";

            List<string> parts = new List<string>();
            if (added > 0)
                parts.Add("+" + added + " new");
            if (removed > 0)
                parts.Add(removed + " removed");
            return string.Join(", ", parts);
        }

        private ApplicantProfile ShowMyDetailsDialog(ApplicantProfile current)
        {
            ApplicantProfile source = current ?? new ApplicantProfile();

            using (Form dialog = new Form())
            {
                dialog.Text = "My Details";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.Sizable;
                dialog.MinimizeBox = false;
                dialog.Size = new Size(660, 760);
                dialog.MinimumSize = new Size(540, 480);
                dialog.Font = new Font("Segoe UI", 9f);

                Label lblIntro = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 48,
                    Padding = new Padding(12, 8, 12, 0),
                    ForeColor = Color.FromArgb(90, 90, 110),
                    Text = "Used to pre-fill job applications. Stored only on this computer. When a form is filled, "
                         + "the AI sees the form's questions, not these values; your summary is sent only to draft "
                         + "answers to custom questions."
                };

                TableLayoutPanel table = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    ColumnCount = 2,
                    Padding = new Padding(12, 4, 24, 12)
                };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                int row = 0;
                Action<string> addHeader = text =>
                {
                    Label header = new Label
                    {
                        Text = text,
                        AutoSize = true,
                        Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                        ForeColor = Color.FromArgb(37, 99, 235),
                        Margin = new Padding(0, row == 0 ? 4 : 14, 0, 4)
                    };
                    table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    table.Controls.Add(header, 0, row);
                    table.SetColumnSpan(header, 2);
                    row++;
                };
                Action<string, Control> addRow = (labelText, input) =>
                {
                    Label label = new Label
                    {
                        Text = labelText,
                        AutoSize = true,
                        Anchor = AnchorStyles.Left | AnchorStyles.Top,
                        Margin = new Padding(0, 6, 8, 0)
                    };
                    input.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                    input.Margin = new Padding(0, 2, 0, 2);
                    table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    table.Controls.Add(label, 0, row);
                    table.Controls.Add(input, 1, row);
                    row++;
                };
                Func<string, TextBox> textField = value => new TextBox { Text = value ?? string.Empty };
                Func<TextBox, Control> withBrowse = box =>
                {
                    TableLayoutPanel picker = new TableLayoutPanel { ColumnCount = 2, Height = 28, Margin = new Padding(0) };
                    picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    picker.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
                    box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                    Button browse = new Button { Text = "Browse...", Width = 80, Anchor = AnchorStyles.Right };
                    browse.Click += (s, e) =>
                    {
                        using (OpenFileDialog open = new OpenFileDialog())
                        {
                            open.Filter = "Documents (*.pdf;*.doc;*.docx;*.txt;*.rtf)|*.pdf;*.doc;*.docx;*.txt;*.rtf";
                            open.CheckFileExists = true;
                            if (open.ShowDialog(dialog) == DialogResult.OK)
                                box.Text = open.FileName;
                        }
                    };
                    picker.Controls.Add(box, 0, 0);
                    picker.Controls.Add(browse, 1, 0);
                    return picker;
                };

                TextBox txtFirstName = textField(source.FirstName);
                TextBox txtLastName = textField(source.LastName);
                TextBox txtEmail = textField(source.Email);
                TextBox txtPhone = textField(source.Phone);
                TextBox txtCity = textField(source.City);
                TextBox txtCountry = textField(source.Country);
                TextBox txtLocation = textField(source.Location);
                TextBox txtLinkedIn = textField(source.LinkedInUrl);
                TextBox txtGitHub = textField(source.GitHubUrl);
                TextBox txtPortfolio = textField(source.PortfolioUrl);
                TextBox txtCompany = textField(source.CurrentCompany);
                TextBox txtTitle = textField(source.CurrentTitle);
                TextBox txtWorkAuthorization = textField(source.WorkAuthorization);
                TextBox txtNoticePeriod = textField(source.NoticePeriod);
                TextBox txtSalary = textField(source.SalaryExpectation);
                TextBox txtResume = textField(source.ResumePath);
                TextBox txtCoverLetter = textField(source.CoverLetterPath);

                const string notSet = "(not set)";
                Func<string, object[], ComboBox> choiceField = (value, choices) =>
                {
                    ComboBox combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                    combo.Items.Add(notSet);
                    combo.Items.AddRange(choices);
                    int index = -1;
                    for (int i = 1; i < combo.Items.Count; i++)
                    {
                        if (string.Equals(combo.Items[i].ToString(), (value ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
                            index = i;
                    }
                    combo.SelectedIndex = index > 0 ? index : 0;
                    return combo;
                };
                Func<ComboBox, string> choiceValue = combo =>
                    combo.SelectedIndex > 0 ? combo.SelectedItem.ToString() : string.Empty;

                object[] yesNo = { ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo };
                object[] yesNoDecline = { ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.ChoiceDecline };

                ComboBox cboSponsorship = choiceField(source.RequiresSponsorship,
                    new object[] { ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo, ApplicantProfile.SponsorshipAskEachTime });
                ComboBox cboAuthorized = choiceField(source.AuthorizedToWork, yesNo);
                ComboBox cboHispanic = choiceField(source.HispanicOrLatino, yesNoDecline);
                ComboBox cboVeteran = choiceField(source.VeteranStatus, yesNoDecline);
                ComboBox cboDisability = choiceField(source.DisabilityStatus, yesNoDecline);

                // Editable: forms word gender options differently, and the user may prefer their own term.
                ComboBox cboGender = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Text = source.Gender ?? string.Empty };
                cboGender.Items.AddRange(new object[] { "Male", "Female", "Non-binary", ApplicantProfile.ChoiceDecline });

                TextBox txtSummary = new TextBox
                {
                    Text = source.ProfessionalSummary ?? string.Empty,
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    Height = 90
                };

                DataGridView gridAnswers = new DataGridView
                {
                    Height = 170,
                    AllowUserToAddRows = true,
                    AllowUserToDeleteRows = true,
                    RowHeadersWidth = 24,
                    AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                    BackgroundColor = Color.White
                };
                gridAnswers.Columns.Add("Question", "Question (as it usually appears)");
                gridAnswers.Columns.Add("Answer", "Your answer");
                if (source.StandardAnswers != null)
                {
                    foreach (KeyValuePair<string, string> answer in source.StandardAnswers)
                        gridAnswers.Rows.Add(answer.Key, answer.Value);
                }

                addHeader("Contact");
                addRow("First name", txtFirstName);
                addRow("Last name", txtLastName);
                addRow("Email", txtEmail);
                addRow("Phone", txtPhone);
                addRow("City", txtCity);
                addRow("Country", txtCountry);
                addRow("Location (dropdowns)", txtLocation);

                addHeader("Links");
                addRow("LinkedIn URL", txtLinkedIn);
                addRow("GitHub URL", txtGitHub);
                addRow("Portfolio URL", txtPortfolio);

                addHeader("Work");
                addRow("Current company", txtCompany);
                addRow("Current title", txtTitle);
                addRow("Work authorisation", txtWorkAuthorization);
                addRow("Requires sponsorship", cboSponsorship);
                addRow("Authorized without sponsorship", cboAuthorized);
                addRow("Notice period", txtNoticePeriod);
                addRow("Salary expectation", txtSalary);

                addHeader("Voluntary self-identification (US forms)");
                addRow("Gender", cboGender);
                addRow("Hispanic or Latino", cboHispanic);
                addRow("Protected veteran", cboVeteran);
                addRow("Disability", cboDisability);

                addHeader("Documents");
                addRow("Resume / CV", withBrowse(txtResume));
                addRow("Cover letter", withBrowse(txtCoverLetter));

                addHeader("About you");
                addRow("Professional summary", txtSummary);

                addHeader("Saved answers to common questions");
                addRow("Answers", gridAnswers);

                Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Color.FromArgb(240, 242, 248) };
                Button btnSave = new Button { Text = "Save", DialogResult = DialogResult.OK, Size = new Size(90, 28), Anchor = AnchorStyles.Right | AnchorStyles.Top };
                Button btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(90, 28), Anchor = AnchorStyles.Right | AnchorStyles.Top };
                footer.Controls.Add(btnSave);
                footer.Controls.Add(btnCancel);
                footer.Resize += (s, e) =>
                {
                    btnCancel.Location = new Point(footer.ClientSize.Width - btnCancel.Width - 16, 10);
                    btnSave.Location = new Point(btnCancel.Left - btnSave.Width - 8, 10);
                };

                dialog.Controls.Add(table);
                dialog.Controls.Add(lblIntro);
                dialog.Controls.Add(footer);
                dialog.AcceptButton = btnSave;
                dialog.CancelButton = btnCancel;

                Func<ApplicantProfile> readProfile = () =>
                {
                    ApplicantProfile profile = new ApplicantProfile
                    {
                        FirstName = txtFirstName.Text,
                        LastName = txtLastName.Text,
                        Email = txtEmail.Text,
                        Phone = txtPhone.Text,
                        City = txtCity.Text,
                        Country = txtCountry.Text,
                        Location = txtLocation.Text,
                        LinkedInUrl = txtLinkedIn.Text,
                        GitHubUrl = txtGitHub.Text,
                        PortfolioUrl = txtPortfolio.Text,
                        CurrentCompany = txtCompany.Text,
                        CurrentTitle = txtTitle.Text,
                        WorkAuthorization = txtWorkAuthorization.Text,
                        RequiresSponsorship = choiceValue(cboSponsorship),
                        AuthorizedToWork = choiceValue(cboAuthorized),
                        Gender = cboGender.Text,
                        HispanicOrLatino = choiceValue(cboHispanic),
                        VeteranStatus = choiceValue(cboVeteran),
                        DisabilityStatus = choiceValue(cboDisability),
                        NoticePeriod = txtNoticePeriod.Text,
                        SalaryExpectation = txtSalary.Text,
                        ResumePath = txtResume.Text,
                        CoverLetterPath = txtCoverLetter.Text,
                        ProfessionalSummary = txtSummary.Text
                    };

                    foreach (DataGridViewRow gridRow in gridAnswers.Rows)
                    {
                        if (gridRow.IsNewRow)
                            continue;
                        string question = Convert.ToString(gridRow.Cells[0].Value).Trim();
                        string answer = Convert.ToString(gridRow.Cells[1].Value).Trim();
                        if (question.Length > 0 && answer.Length > 0)
                            profile.StandardAnswers[question] = answer;
                    }

                    return profile;
                };

                ApplicantProfile result = null;
                dialog.FormClosing += (s, e) =>
                {
                    if (dialog.DialogResult != DialogResult.OK)
                        return;

                    gridAnswers.EndEdit();
                    ApplicantProfile candidate = readProfile();
                    List<string> problems = ApplicantProfileValidator.Validate(candidate);
                    if (problems.Count > 0)
                    {
                        MessageBox.Show(dialog, "Please fix the following:\r\n\r\n- " + string.Join("\r\n- ", problems),
                            "My Details", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        e.Cancel = true;
                        return;
                    }

                    result = candidate;
                };

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return null;

                return result;
            }
        }

        private void ShowApplyResultDialog(ApplicationAssistResult result, IWin32Window owner)
        {
            ApplicationAssistResult outcome = result ?? new ApplicationAssistResult();

            using (Form dialog = new Form())
            {
                dialog.Text = "Application pre-filled - review before submitting";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.Sizable;
                dialog.MinimizeBox = false;
                dialog.Size = new Size(720, 560);
                dialog.MinimumSize = new Size(520, 360);
                dialog.Font = new Font("Segoe UI", 9f);

                FlowLayoutPanel header = new FlowLayoutPanel
                {
                    Dock = DockStyle.Top,
                    AutoSize = true,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    Padding = new Padding(12, 10, 12, 6)
                };

                header.Controls.Add(new Label
                {
                    Text = string.IsNullOrWhiteSpace(outcome.JobTitle) ? outcome.Platform : outcome.JobTitle,
                    AutoSize = true,
                    MaximumSize = new Size(680, 0),
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(30, 30, 50)
                });

                header.Controls.Add(new Label
                {
                    Text = outcome.Platform + " - "
                         + outcome.Count(FieldOutcomeStatus.Filled) + " filled, "
                         + outcome.Count(FieldOutcomeStatus.Generated) + " drafted by AI, "
                         + outcome.Count(FieldOutcomeStatus.Uploaded) + " attached, "
                         + outcome.Count(FieldOutcomeStatus.Skipped) + " left for you, "
                         + outcome.Count(FieldOutcomeStatus.Failed) + " failed",
                    AutoSize = true,
                    Margin = new Padding(0, 4, 0, 4),
                    ForeColor = Color.FromArgb(90, 90, 110)
                });

                foreach (string warning in outcome.Warnings)
                {
                    header.Controls.Add(new Label
                    {
                        Text = "! " + warning,
                        AutoSize = true,
                        MaximumSize = new Size(680, 0),
                        Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                        ForeColor = Color.FromArgb(170, 95, 0),
                        Margin = new Padding(0, 2, 0, 2)
                    });
                }

                ListView list = new ListView
                {
                    Dock = DockStyle.Fill,
                    View = View.Details,
                    FullRowSelect = true,
                    GridLines = true,
                    HeaderStyle = ColumnHeaderStyle.Nonclickable
                };
                list.Columns.Add("Field", 280);
                list.Columns.Add("Result", 120);
                list.Columns.Add("Note", 280);

                foreach (ApplicationFieldOutcome field in outcome.Fields)
                {
                    string label = string.IsNullOrWhiteSpace(field.Label) ? field.Selector : field.Label;
                    if (field.Required)
                        label += " *";

                    ListViewItem item = new ListViewItem(new[] { label, DescribeFieldStatus(field.Status), field.Note });
                    if (field.Status == FieldOutcomeStatus.Failed || (field.Required && field.Status == FieldOutcomeStatus.Skipped))
                        item.ForeColor = Color.FromArgb(175, 45, 45);
                    else if (field.Status == FieldOutcomeStatus.Generated)
                        item.ForeColor = Color.FromArgb(170, 95, 0);
                    else if (field.Status == FieldOutcomeStatus.Skipped)
                        item.ForeColor = Color.FromArgb(120, 120, 135);
                    list.Items.Add(item);
                }

                Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Color.FromArgb(240, 242, 248) };
                Label lblReminder = new Label
                {
                    Text = "Nothing was submitted. Check every field in Edge, then submit the application yourself.",
                    AutoSize = true,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(37, 99, 235),
                    Location = new Point(12, 16)
                };
                Button btnClose = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(90, 28) };
                footer.Controls.Add(lblReminder);
                footer.Controls.Add(btnClose);
                footer.Resize += (s, e) => btnClose.Location = new Point(footer.ClientSize.Width - btnClose.Width - 12, 10);

                dialog.Controls.Add(list);
                dialog.Controls.Add(header);
                dialog.Controls.Add(footer);
                dialog.CancelButton = btnClose;
                dialog.AcceptButton = btnClose;

                dialog.ShowDialog(owner ?? this);
            }
        }

        private const string ChooseTabsTitle = "Choose Tabs";

        /// <summary>One job tab listed in the Choose Tabs pane.</summary>
        private class ChooseTabsRow
        {
            public BrowserTab Tab { get; set; }
            public Panel Panel { get; set; }
            public CheckBox Check { get; set; }
            public ComboBox Sponsorship { get; set; }
            public Label Status { get; set; }
            public TabApplyState? State { get; set; }
            public ApplicationAssistResult Result { get; set; }
        }

        /// <summary>
        /// Lists the supported job tabs open in Edge and fills the ones the user ticks.
        /// Nothing is submitted. Each chosen tab is brought to the front to attach to it, again if
        /// the user switched tabs at that moment. Filled tabs are unticked so Apply retries the rest.
        /// </summary>
        private void ShowChooseTabsPane(ApplicantProfile applicant, IBrowserAutomation browser)
        {
            bool askSponsorship = applicant.AsksSponsorshipEachTime();
            List<ChooseTabsRow> rows = new List<ChooseTabsRow>();
            System.Threading.CancellationTokenSource running = null;
            bool closeWhenStopped = false;

            using (Form pane = new Form())
            using (ToolTip tips = new ToolTip())
            {
                pane.Text = ChooseTabsTitle + " - fill several job applications";
                pane.StartPosition = FormStartPosition.CenterParent;
                pane.FormBorderStyle = FormBorderStyle.Sizable;
                pane.MinimizeBox = false;
                pane.Size = new Size(820, 540);
                pane.MinimumSize = new Size(640, 360);
                pane.Font = new Font("Segoe UI", 9f);

                Label lblIntro = new Label
                {
                    Text = "Tick the job applications to fill. Edge switches to each chosen tab briefly to attach to it, "
                         + "then filling carries on in the background. Nothing is submitted.\r\n"
                         + "Searchable dropdowns on tabs that are not in front may be left for you to choose.",
                    Dock = DockStyle.Top,
                    Height = 52,
                    Padding = new Padding(12, 8, 12, 4),
                    ForeColor = Color.FromArgb(70, 70, 90)
                };

                FlowLayoutPanel list = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    AutoScroll = true,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    BackColor = Color.White,
                    Padding = new Padding(8)
                };

                Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Color.FromArgb(240, 242, 248) };
                Button btnSelectAll = new Button { Text = "Select all", Size = new Size(90, 28), Location = new Point(12, 10) };
                Button btnRefresh = new Button { Text = "Refresh", Size = new Size(90, 28), Location = new Point(108, 10) };
                Label lblSummary = new Label { AutoSize = true, Location = new Point(208, 16), ForeColor = Color.FromArgb(90, 90, 110) };
                Button btnApply = new Button
                {
                    Text = "Apply",
                    Size = new Size(90, 28),
                    BackColor = Color.FromArgb(37, 99, 235),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Enabled = false
                };
                Button btnClose = new Button { Text = "Close", Size = new Size(90, 28) };
                footer.Controls.AddRange(new Control[] { btnSelectAll, btnRefresh, lblSummary, btnApply, btnClose });
                footer.Resize += (s, e) =>
                {
                    btnClose.Location = new Point(footer.ClientSize.Width - btnClose.Width - 12, 10);
                    btnApply.Location = new Point(btnClose.Left - btnApply.Width - 8, 10);
                };

                Func<int> rowWidth = () => Math.Max(400, list.ClientSize.Width - list.Padding.Horizontal - 4);
                list.Resize += (s, e) =>
                {
                    foreach (ChooseTabsRow row in rows)
                        row.Panel.Width = rowWidth();
                };

                Action updateSummary = () =>
                {
                    if (running != null)
                        return;

                    List<ChooseTabsRow> ticked = rows.Where(r => r.Check.Checked).ToList();
                    bool answered = !askSponsorship || ticked.All(r => r.Sponsorship.SelectedIndex >= 0);
                    if (ticked.Count == 0)
                        lblSummary.Text = rows.Count + " job tab(s) found";
                    else
                        lblSummary.Text = ticked.Count + " selected - about " + ticked.Count + "-" + (ticked.Count * 3) + " cents of AI usage"
                            + (answered ? string.Empty : " - answer sponsorship for each");
                    btnApply.Enabled = ticked.Count > 0 && answered;
                    btnSelectAll.Enabled = rows.Count > 0;
                };

                Action<bool> setEditable = editable =>
                {
                    foreach (ChooseTabsRow row in rows)
                    {
                        row.Check.Enabled = editable;
                        if (row.Sponsorship != null)
                            row.Sponsorship.Enabled = editable;
                    }
                    btnSelectAll.Enabled = editable && rows.Count > 0;
                    btnRefresh.Enabled = editable;
                };

                Func<Task> loadTabs = async () =>
                {
                    foreach (ChooseTabsRow row in rows)
                        row.Panel.Dispose();
                    rows.Clear();
                    list.Controls.Clear();
                    lblSummary.Text = "Looking for job tabs in Edge...";
                    btnApply.Enabled = false;
                    btnRefresh.Enabled = false;

                    List<BrowserTab> tabs;
                    try
                    {
                        // Scoped to supported job hosts only; never lists the user's other tabs.
                        tabs = await browser.FindTabsAsync(SupportedAtsPlatforms.TabUrlPatterns);
                    }
                    catch (Exception ex)
                    {
                        OpenCliException cliError = ex as OpenCliException;
                        if (cliError != null)
                            AppLog.Warning("ApplyAssist", "ChooseTabs", "Listing tabs failed. Code: " + cliError.Code + ", exit code: " + cliError.ExitCode + ".");
                        else
                            AppLog.Error("ApplyAssist", "ChooseTabs", "Listing tabs failed.", ex);
                        if (!pane.IsDisposed)
                        {
                            lblSummary.Text = "Could not list the tabs in Edge.";
                            btnRefresh.Enabled = true;
                            MessageBox.Show(pane, ex.Message, ChooseTabsTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        return;
                    }

                    if (pane.IsDisposed)
                        return;

                    btnRefresh.Enabled = true;
                    if (tabs.Count == 0)
                    {
                        list.Controls.Add(new Label
                        {
                            Text = "No " + SupportedAtsPlatforms.SupportedNames + " job tabs are open in Edge. "
                                 + "Open the job applications, then click Refresh.",
                            AutoSize = true,
                            Margin = new Padding(8),
                            ForeColor = Color.FromArgb(90, 90, 110)
                        });
                    }

                    foreach (BrowserTab tab in tabs)
                    {
                        ChooseTabsRow row = CreateChooseTabsRow(tab, askSponsorship, rowWidth());
                        row.Check.CheckedChanged += (s, e) => updateSummary();
                        if (row.Sponsorship != null)
                            row.Sponsorship.SelectedIndexChanged += (s, e) => updateSummary();

                        EventHandler openResult = (s, e) =>
                        {
                            if (row.Result != null)
                                ShowApplyResultDialog(row.Result, pane);
                        };
                        row.Panel.Click += openResult;
                        foreach (Control child in row.Panel.Controls)
                        {
                            if (child is Label)
                                child.Click += openResult;
                        }

                        rows.Add(row);
                        list.Controls.Add(row.Panel);
                    }
                    updateSummary();
                };

                btnSelectAll.Click += (s, e) =>
                {
                    bool tickAll = rows.Any(r => !r.Check.Checked);
                    foreach (ChooseTabsRow row in rows)
                        row.Check.Checked = tickAll;
                };

                btnRefresh.Click += async (s, e) => await loadTabs();
                btnClose.Click += (s, e) => pane.Close();

                btnApply.Click += async (s, e) =>
                {
                    List<ChooseTabsRow> chosen = rows.Where(r => r.Check.Checked).ToList();
                    if (chosen.Count == 0)
                        return;

                    bool severalWindows = chosen.Select(r => r.Tab.WindowId).Distinct().Count() > 1;
                    DialogResult confirm = MessageBox.Show(pane,
                        "Fill " + chosen.Count + " job application(s)?\r\n\r\n"
                        + "Edge will switch to each chosen tab to attach to it"
                        + (severalWindows ? ", and its windows may come to the front" : string.Empty) + ". "
                        + "If you switch tabs at that moment, Edge switches back to try again. "
                        + "This uses about " + chosen.Count + "-" + (chosen.Count * 3) + " cents of AI usage.\r\n\r\n"
                        + "Nothing is submitted: review each tab and submit it yourself.",
                        ChooseTabsTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                    if (confirm != DialogResult.OK)
                        return;

                    running = new System.Threading.CancellationTokenSource();
                    setEditable(false);
                    btnApply.Enabled = false;
                    btnApply.Text = "Filling...";
                    lblSummary.Text = "Filling " + chosen.Count + " application(s)...";

                    // Only the chosen rows start over; unticked rows keep their last result to review.
                    Dictionary<long, ChooseTabsRow> byTab = new Dictionary<long, ChooseTabsRow>();
                    foreach (ChooseTabsRow row in chosen)
                    {
                        row.Result = null;
                        row.State = null;
                        row.Panel.Cursor = Cursors.Default;
                        row.Status.Text = string.Empty;
                        tips.SetToolTip(row.Status, null);
                    }
                    foreach (ChooseTabsRow row in chosen)
                        byTab[row.Tab.TabId] = row;

                    List<TabApplyRequest> requests = chosen.Select(r => new TabApplyRequest
                    {
                        Tab = r.Tab,
                        SponsorshipAnswer = askSponsorship ? (string)r.Sponsorship.SelectedItem : string.Empty
                    }).ToList();

                    Progress<TabApplyProgress> progress = new Progress<TabApplyProgress>(p =>
                    {
                        ChooseTabsRow row;
                        if (byTab.TryGetValue(p.TabId, out row) && !row.Panel.IsDisposed)
                            ShowTabProgress(row, p, tips);
                    });

                    GatedBrowserAutomation gated = new GatedBrowserAutomation(browser, Math.Max(1, _config.OpenCli.MaxParallelFills));
                    MultiTabApplyService service = new MultiTabApplyService(gated, new ApplicationAssistService(_provider, _promptLoader, gated));

                    Stopwatch stopwatch = Stopwatch.StartNew();
                    AppLog.Info("ApplyAssist", "ChooseTabs", "Started for " + chosen.Count + " tab(s). Provider: " + DescribeProvider(_provider));
                    try
                    {
                        await service.RunAsync(applicant, requests, progress, running.Token);
                    }
                    catch (Exception ex)
                    {
                        AppLog.Error("ApplyAssist", "ChooseTabs", "Failed after " + stopwatch.ElapsedMilliseconds + " ms.", ex);
                        if (!pane.IsDisposed)
                            MessageBox.Show(pane, "Could not fill the applications.\r\n\r\n" + ex.Message, ChooseTabsTitle,
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        running.Dispose();
                        running = null;
                    }

                    if (pane.IsDisposed)
                        return;

                    // Progress reports are posted to this thread; let the last ones land first.
                    await Task.Yield();

                    int done = chosen.Count(r => r.State == TabApplyState.Done);
                    int failed = chosen.Count(r => r.State == TabApplyState.Failed);
                    int stopped = chosen.Count - done - failed;
                    AppLog.Info("ApplyAssist", "ChooseTabs", "Finished in " + stopwatch.ElapsedMilliseconds + " ms. Done: " + done
                        + ", failed: " + failed + ", stopped: " + stopped + ".");

                    btnApply.Text = "Apply";
                    setEditable(true);

                    // Untick filled tabs so clicking Apply again retries only the ones left.
                    foreach (ChooseTabsRow row in chosen.Where(r => r.State == TabApplyState.Done))
                        row.Check.Checked = false;

                    updateSummary();
                    lblSummary.Text = done + " filled, " + failed + " failed" + (stopped > 0 ? ", " + stopped + " stopped" : string.Empty)
                        + (done > 0 ? " - click a row to review its fields" : string.Empty)
                        + (done < chosen.Count ? " - click Apply to retry the ticked tabs" : string.Empty);

                    if (closeWhenStopped)
                    {
                        pane.Close();
                        return;
                    }
                    if (severalWindows)
                        pane.Activate();
                };

                pane.FormClosing += (s, e) =>
                {
                    if (running == null)
                        return;

                    e.Cancel = true;
                    if (closeWhenStopped)
                        return;

                    DialogResult stop = MessageBox.Show(pane,
                        "Stop filling? Tabs already filled stay as they are, and the rest are left untouched.",
                        ChooseTabsTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (stop != DialogResult.Yes)
                        return;

                    closeWhenStopped = true;
                    lblSummary.Text = "Stopping...";
                    running.Cancel();
                };

                pane.Shown += async (s, e) => await loadTabs();

                pane.Controls.Add(list);
                pane.Controls.Add(lblIntro);
                pane.Controls.Add(footer);
                pane.CancelButton = btnClose;

                pane.ShowDialog(this);
            }
        }

        private static ChooseTabsRow CreateChooseTabsRow(BrowserTab tab, bool askSponsorship, int width)
        {
            ChooseTabsRow row = new ChooseTabsRow { Tab = tab };
            row.Panel = new Panel
            {
                Width = width,
                Height = 62,
                Margin = new Padding(0, 0, 0, 4),
                BackColor = Color.FromArgb(248, 250, 255)
            };
            Panel panel = row.Panel;
            panel.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(Color.FromArgb(205, 214, 230)))
                    e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
            };

            const int statusWidth = 220;
            const int sponsorshipWidth = 100;
            int rightColumns = statusWidth + (askSponsorship ? sponsorshipWidth + 12 : 0) + 12;

            row.Check = new CheckBox { AutoSize = true, Location = new Point(10, 22) };

            string platform = SupportedAtsPlatforms.Detect(tab.Url);
            Label lblTitle = new Label
            {
                Text = (platform.Length > 0 ? platform + " - " : string.Empty) + (string.IsNullOrWhiteSpace(tab.Title) ? "(untitled tab)" : tab.Title),
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(34, 9),
                Size = new Size(width - 34 - rightColumns, 20),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 30, 50),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };
            Label lblUrl = new Label
            {
                Text = tab.Url,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(34, 31),
                Size = new Size(width - 34 - rightColumns, 20),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(110, 110, 130),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };

            row.Status = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(width - statusWidth - 8, 6),
                Size = new Size(statusWidth, 50),
                Font = new Font("Segoe UI", 8.5f),
                TextAlign = ContentAlignment.MiddleLeft,
                Anchor = AnchorStyles.Right | AnchorStyles.Top
            };

            panel.Controls.Add(row.Check);
            panel.Controls.Add(lblTitle);
            panel.Controls.Add(lblUrl);
            panel.Controls.Add(row.Status);

            if (askSponsorship)
            {
                int left = width - statusWidth - 8 - sponsorshipWidth - 12;
                panel.Controls.Add(new Label
                {
                    Text = "Sponsorship?",
                    AutoSize = true,
                    Location = new Point(left, 8),
                    Font = new Font("Segoe UI", 8f),
                    ForeColor = Color.FromArgb(90, 90, 110),
                    Anchor = AnchorStyles.Right | AnchorStyles.Top
                });
                row.Sponsorship = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(left, 28),
                    Width = sponsorshipWidth,
                    Anchor = AnchorStyles.Right | AnchorStyles.Top
                };
                row.Sponsorship.Items.AddRange(new object[] { ApplicantProfile.ChoiceYes, ApplicantProfile.ChoiceNo });
                panel.Controls.Add(row.Sponsorship);
            }

            return row;
        }

        private static void ShowTabProgress(ChooseTabsRow row, TabApplyProgress progress, ToolTip tips)
        {
            row.State = progress.State;
            string tip = null;
            switch (progress.State)
            {
                case TabApplyState.Queued:
                    row.Status.Text = "Waiting...";
                    row.Status.ForeColor = Color.FromArgb(120, 120, 135);
                    break;
                case TabApplyState.Attaching:
                    row.Status.Text = "Bringing to front...";
                    row.Status.ForeColor = Color.FromArgb(37, 99, 235);
                    break;
                case TabApplyState.Filling:
                    row.Status.Text = "Filling...";
                    row.Status.ForeColor = Color.FromArgb(37, 99, 235);
                    break;
                case TabApplyState.Done:
                    ApplicationAssistResult result = progress.Result ?? new ApplicationAssistResult();
                    row.Result = result;
                    row.Status.Text = DescribeTabOutcome(result);
                    bool needsAttention = result.Warnings.Count > 0 || result.Count(FieldOutcomeStatus.Failed) > 0;
                    row.Status.ForeColor = needsAttention ? Color.FromArgb(170, 95, 0) : Color.FromArgb(40, 130, 70);
                    row.Panel.Cursor = Cursors.Hand;
                    if (result.Warnings.Count > 0)
                        tip = string.Join("\r\n", result.Warnings);
                    break;
                case TabApplyState.Failed:
                    row.Status.Text = "Failed: " + progress.Message;
                    row.Status.ForeColor = Color.FromArgb(175, 45, 45);
                    tip = progress.Message;
                    break;
                default:
                    row.Status.Text = "Stopped";
                    row.Status.ForeColor = Color.FromArgb(120, 120, 135);
                    break;
            }
            tips.SetToolTip(row.Status, tip);
        }

        private static string DescribeTabOutcome(ApplicationAssistResult result)
        {
            string counts = result.Count(FieldOutcomeStatus.Filled) + " filled - "
                + result.Count(FieldOutcomeStatus.Generated) + " AI drafts - "
                + result.Count(FieldOutcomeStatus.Uploaded) + " attached\r\n"
                + result.Count(FieldOutcomeStatus.Skipped) + " left for you - "
                + result.Count(FieldOutcomeStatus.Failed) + " failed";
            string warnings = result.Warnings.Count > 0 ? result.Warnings.Count + " warning(s) - " : string.Empty;
            return counts + "\r\n" + warnings + "click to review";
        }

        private static string DescribeFieldStatus(FieldOutcomeStatus status)
        {
            switch (status)
            {
                case FieldOutcomeStatus.Filled: return "Filled";
                case FieldOutcomeStatus.Generated: return "AI draft - review";
                case FieldOutcomeStatus.Uploaded: return "File attached";
                case FieldOutcomeStatus.Skipped: return "Left for you";
                default: return "Failed";
            }
        }

        private class DescribeRoleDialogResult
        {
            public string Description { get; set; }
            public bool SaveAsNewProfile { get; set; }
        }

        private class CopyChipsDialogResult
        {
            public SearchProfile Source { get; set; }
            public ChipCategory Categories { get; set; }
            public bool Replace { get; set; }
        }

        private class AtsRangeButtonInfo
        {
            public AtsRangeButtonInfo(int firstId, int lastId)
            {
                FirstId = firstId;
                LastId = lastId;
            }

            public int FirstId { get; private set; }
            public int LastId { get; private set; }
        }
    }

    /// <summary>
    /// Panel that suppresses the AutoScroll "jump to focused control" behaviour.
    /// Without this, clicking a checkbox inside the scrollable editor shifts the
    /// content under the cursor and the wrong item gets toggled (issue #30).
    /// Mouse-wheel and scrollbar scrolling are unaffected.
    /// </summary>
    public class NoScrollJumpPanel : Panel
    {
        protected override Point ScrollToControl(Control activeControl)
        {
            return DisplayRectangle.Location;
        }
    }
}
