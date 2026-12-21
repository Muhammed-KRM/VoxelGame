#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using Stratocraft.UI.Config;
using Stratocraft.UI.Persistence;
using Stratocraft.UI.ViewModels;

namespace Stratocraft.UI.Toolkit.Screens
{
    /// <summary>
    /// Arkadaslarla Oyna (Listen-Server Host / Invite Code / LAN / IP:Port) +
    /// Sanallastirilmis Genel Sunucu Tarayicisi (MultiColumnListView) + Dedicated Sunucu Sihirbazi.
    /// </summary>
    public sealed class FriendsAndServerBrowserView
    {
        private readonly MainMenuNavigationViewModel _nav;
        private readonly HostSessionViewModel _hostVm;
        private readonly ServerBrowserViewModel _browserVm;
        private readonly DedicatedLauncherConfigViewModel _dedicatedVm;

        private readonly Label _inviteCodeLabel;
        private readonly ScrollView _lanRoomsScroll;
        private readonly VisualElement _browserTabsStrip;
        private readonly ListView _serverListView;
        private readonly VisualElement _serverRuleDrawer;
        private readonly TextField _dedicatedCliPreview;
        private readonly TextField _dedicatedJsonPreview;
        private readonly List<int> _virtualRowIndices = new List<int>(256);

        public VisualElement FriendsRoot { get; }
        public VisualElement ServerBrowserRoot { get; }
        public VisualElement DedicatedConfigRoot { get; }

        public FriendsAndServerBrowserView(
            MainMenuNavigationViewModel nav,
            HostSessionViewModel hostVm,
            ServerBrowserViewModel browserVm,
            DedicatedLauncherConfigViewModel dedicatedVm)
        {
            _nav = nav;
            _hostVm = hostVm;
            _browserVm = browserVm;
            _dedicatedVm = dedicatedVm;

            _inviteCodeLabel = new Label(_hostVm.CurrentInviteCode);
            _lanRoomsScroll = new ScrollView(ScrollViewMode.Vertical);
            _browserTabsStrip = new VisualElement();
            _serverListView = new ListView();
            _serverRuleDrawer = StratocraftUiStyleHelper.CreatePanel(14f);
            _dedicatedCliPreview = new TextField("Başlatma CLI Komutu") { isReadOnly = true, multiline = true };
            _dedicatedJsonPreview = new TextField("ServerConfig.json Önizleme") { isReadOnly = true, multiline = true };

            FriendsRoot = BuildFriendsScreen();
            ServerBrowserRoot = BuildServerBrowserScreen();
            DedicatedConfigRoot = BuildDedicatedScreen();

            _dedicatedVm.OnPreviewUpdated += RefreshDedicatedPreviews;
            RefreshDedicatedPreviews();
        }

        public void PrepareHostWithWorld(WorldSlotEntry slot)
        {
            _hostVm.SelectedWorldSlot = slot;
            _hostVm.RoomName = slot.Metadata.DisplayName + " (Co-op)";
            _hostVm.RegenerateInviteCode();
            _inviteCodeLabel.text = _hostVm.CurrentInviteCode;
            RefreshLanList();
        }

        public void RefreshLanList()
        {
            _lanRoomsScroll.Clear();
            if (_hostVm.LanRooms.Count == 0)
            {
                var empty = new Label("Yerel ağda (UDP 47777) açık oda aranıyor...");
                empty.style.color = StratocraftUiStyleHelper.TextSecondary;
                _lanRoomsScroll.Add(empty);
                return;
            }

            for (int i = 0; i < _hostVm.LanRooms.Count; i++)
            {
                LanDiscoveredRoomEntry room = _hostVm.LanRooms[i];
                var row = new VisualElement();
                row.AddToClassList("sc-card");
                row.style.flexDirection = FlexDirection.Row;
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.alignItems = Align.Center;
                row.style.backgroundColor = StratocraftUiStyleHelper.BgCard;
                row.style.paddingLeft = 10;
                row.style.paddingRight = 10;
                row.style.paddingTop = 8;
                row.style.paddingBottom = 8;
                row.style.marginBottom = 6;

                var info = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1})  ·  {2}/{3}  ·  {4} ms",
                    room.RoomName, room.HostName, room.CurrentPlayers, room.MaxPlayers, room.PingMs));
                info.style.color = StratocraftUiStyleHelper.TextPrimary;

                Button joinBtn = StratocraftUiStyleHelper.CreateButton("Katıl", () =>
                {
                    _nav.JoinServer(new JoinServerRequest
                    {
                        HostAddress = room.IpAddress,
                        Port = room.Port,
                        ServerName = room.RoomName,
                        IsLanJoin = true
                    });
                }, "primary", centered: true);
                joinBtn.style.marginBottom = 0;
                joinBtn.style.height = 30;

                row.Add(info);
                row.Add(joinBtn);
                _lanRoomsScroll.Add(row);
            }
        }

        public void RefreshServerBrowser()
        {
            _browserVm.ApplyFilterAndSortZeroAlloc();
            RebuildBrowserTabs();

            _virtualRowIndices.Clear();
            for (int i = 0; i < _browserVm.FilteredCount; i++)
            {
                _virtualRowIndices.Add(i);
            }

            _serverListView.itemsSource = _virtualRowIndices;
            _serverListView.Rebuild();
            RebuildRuleDrawer();
        }

        private VisualElement BuildFriendsScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Arkadaşlarla Oyna (Listen-Server Co-op)",
                "Tek tıkla yerel oda kur, STRT davet kodu paylaş veya LAN / IP:Port ile katıl",
                () => _nav.NavigateBack()));

            var cols = new VisualElement();
            cols.style.flexDirection = FlexDirection.Row;
            cols.style.flexGrow = 1;
            cols.style.minHeight = 0;

            // Sol sutun: Oda Kur (Host)
            VisualElement hostPanel = StratocraftUiStyleHelper.CreatePanel(16f);
            hostPanel.style.flexGrow = 1;
            hostPanel.style.marginRight = 14;

            var hostTitle = new Label("1-Tık Oda Kur (Host Listen-Server)");
            hostTitle.style.fontSize = 17;
            hostTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            hostTitle.style.color = StratocraftUiStyleHelper.AccentAmber;
            hostTitle.style.marginBottom = 10;
            hostPanel.Add(hostTitle);

            var roomNameField = new TextField("Oda Adı") { value = _hostVm.RoomName, maxLength = 48 };
            roomNameField.style.marginBottom = 8;
            roomNameField.RegisterValueChangedCallback(evt => _hostVm.RoomName = evt.newValue);
            hostPanel.Add(roomNameField);

            var passField = new TextField("Parola (Opsiyonel)") { value = _hostVm.Password, isPasswordField = true, maxLength = 32 };
            passField.style.marginBottom = 8;
            passField.RegisterValueChangedCallback(evt => _hostVm.Password = evt.newValue);
            hostPanel.Add(passField);

            hostPanel.Add(StratocraftUiStyleHelper.CreateChoiceRow(
                "Görünürlük", "Oda keşif görünürlüğü",
                new List<string> { "Yalnızca LAN", "Davet Koduyla (Özel)", "Arkadaşlar", "Genel Liste" },
                (int)_hostVm.Visibility,
                idx => _hostVm.Visibility = (RoomVisibilityMode)idx));

            var warnLbl = new Label("⚠ 16+ oyuncu için Dedicated Sunucu önerilir.");
            warnLbl.style.color = StratocraftUiStyleHelper.AccentAmber;
            warnLbl.style.fontSize = 12;
            warnLbl.style.display = _hostVm.HasHighPlayerCountHardwareWarning ? DisplayStyle.Flex : DisplayStyle.None;

            hostPanel.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Maksimum Oyuncu", "2–16 önerilen (17–32 yüksek donanım gerektirir)",
                _hostVm.MaxPlayers, 2, 32, " kişi",
                v =>
                {
                    _hostVm.MaxPlayers = v;
                    warnLbl.style.display = _hostVm.HasHighPlayerCountHardwareWarning ? DisplayStyle.Flex : DisplayStyle.None;
                }));
            hostPanel.Add(warnLbl);

            var inviteRow = new VisualElement();
            inviteRow.style.flexDirection = FlexDirection.Row;
            inviteRow.style.alignItems = Align.Center;
            inviteRow.style.justifyContent = Justify.SpaceBetween;
            inviteRow.style.marginTop = 8;
            inviteRow.style.marginBottom = 12;

            _inviteCodeLabel.style.fontSize = 16;
            _inviteCodeLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _inviteCodeLabel.style.color = StratocraftUiStyleHelper.AccentEmerald;

            var inviteBtns = new VisualElement();
            inviteBtns.style.flexDirection = FlexDirection.Row;
            Button copyInvite = StratocraftUiStyleHelper.CreateButton("Kopyala", () =>
            {
                GUIUtility.systemCopyBuffer = _hostVm.CurrentInviteCode;
                _nav.ToastFeed.Publish("Davet kodu panoya kopyalandı: " + _hostVm.CurrentInviteCode, 3.0f);
            }, "amber", centered: true);
            copyInvite.style.marginBottom = 0;

            Button regenInvite = StratocraftUiStyleHelper.CreateButton("Yenile", () =>
            {
                _inviteCodeLabel.text = _hostVm.RegenerateInviteCode();
            }, "default", centered: true);
            regenInvite.style.marginBottom = 0;
            regenInvite.style.marginLeft = 6;

            inviteBtns.Add(copyInvite);
            inviteBtns.Add(regenInvite);
            inviteRow.Add(_inviteCodeLabel);
            inviteRow.Add(inviteBtns);
            hostPanel.Add(inviteRow);

            hostPanel.Add(StratocraftUiStyleHelper.CreateButton("▶  Odayı Başlat (Listen-Server)", () =>
            {
                _nav.HostListenServer(_hostVm.BuildHostRequest());
            }, "primary", centered: true));

            // Sag sutun: Katil (Davet Kodu / LAN / IP:Port)
            VisualElement joinPanel = StratocraftUiStyleHelper.CreatePanel(16f);
            joinPanel.style.flexGrow = 1;

            var joinTitle = new Label("Odaya Katıl (Davet Kodu · LAN · IP:Port)");
            joinTitle.style.fontSize = 17;
            joinTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            joinTitle.style.color = StratocraftUiStyleHelper.AccentEmerald;
            joinTitle.style.marginBottom = 10;
            joinPanel.Add(joinTitle);

            var inviteInput = new TextField("Davet Kodu (STRT-XXXX-XXXX-XXXX)") { value = string.Empty };
            inviteInput.style.marginBottom = 6;
            var joinPassInput = new TextField("Oda Parolası") { value = string.Empty, isPasswordField = true };
            joinPassInput.style.marginBottom = 8;

            Button joinByCodeBtn = StratocraftUiStyleHelper.CreateButton("Davet Kodu ile Bağlan", () =>
            {
                if (HostSessionViewModel.TryDecodeInviteCode(inviteInput.value, out string ip, out int port, out _))
                {
                    _nav.JoinServer(new JoinServerRequest
                    {
                        HostAddress = ip,
                        Port = port,
                        Password = joinPassInput.value,
                        InviteCode = inviteInput.value.Trim()
                    });
                }
                else
                {
                    _nav.ToastFeed.Publish("Geçersiz davet kodu formatı.", 3.5f, isWarning: true);
                }
            }, "amber", centered: true);

            var directIpInput = new TextField("Doğrudan IP:Port") { value = "127.0.0.1:7777" };
            directIpInput.style.marginTop = 8;
            directIpInput.style.marginBottom = 6;

            Button joinDirectBtn = StratocraftUiStyleHelper.CreateButton("IP:Port ile Katıl", () =>
            {
                if (ServerBrowserViewModel.TryValidateDirectAddress(directIpInput.value, 7777, out string host, out int port, out string err))
                {
                    _nav.JoinServer(new JoinServerRequest
                    {
                        HostAddress = host,
                        Port = port,
                        Password = joinPassInput.value
                    });
                }
                else
                {
                    _nav.ToastFeed.Publish(err, 3.5f, isWarning: true);
                }
            }, "primary", centered: true);

            var lanHeader = new Label("Yerel Ağ (LAN) Odaları:");
            lanHeader.style.color = StratocraftUiStyleHelper.TextSecondary;
            lanHeader.style.marginTop = 10;
            lanHeader.style.marginBottom = 6;
            _lanRoomsScroll.style.flexGrow = 1;

            joinPanel.Add(inviteInput);
            joinPanel.Add(joinPassInput);
            joinPanel.Add(joinByCodeBtn);
            joinPanel.Add(directIpInput);
            joinPanel.Add(joinDirectBtn);
            joinPanel.Add(lanHeader);
            joinPanel.Add(_lanRoomsScroll);

            cols.Add(hostPanel);
            cols.Add(joinPanel);
            screen.Add(cols);
            return screen;
        }

        private VisualElement BuildServerBrowserScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Çok Oyunculu — Genel Sunucu Tarayıcısı",
                "Sanallaştırılmış 5.000+ satır listesi · 0 B GC filtreleme · Zero-Trust Mod doğrulaması",
                () => _nav.NavigateBack()));

            var topControls = new VisualElement();
            topControls.style.flexDirection = FlexDirection.Row;
            topControls.style.justifyContent = Justify.SpaceBetween;
            topControls.style.alignItems = Align.Center;
            topControls.style.marginBottom = 8;

            _browserTabsStrip.style.flexDirection = FlexDirection.Row;
            _browserTabsStrip.style.flexWrap = Wrap.Wrap;

            Button dedicatedBtn = StratocraftUiStyleHelper.CreateButton("⚙ Dedicated Sunucu Sihirbazı", () =>
            {
                _nav.NavigateTo(MenuScreenState.DedicatedConfig);
            }, "amber", centered: true);
            dedicatedBtn.style.marginBottom = 0;

            topControls.Add(_browserTabsStrip);
            topControls.Add(dedicatedBtn);

            // Arama ve filtre cubugu
            var filterBar = new VisualElement();
            filterBar.style.flexDirection = FlexDirection.Row;
            filterBar.style.flexWrap = Wrap.Wrap;
            filterBar.style.alignItems = Align.Center;
            filterBar.style.marginBottom = 10;

            var searchField = new TextField { value = string.Empty };
            searchField.style.width = 220;
            searchField.style.marginRight = 8;
            searchField.RegisterValueChangedCallback(evt =>
            {
                _browserVm.SearchText = evt.newValue;
                RefreshServerBrowser();
            });

            var regionDd = new DropdownField(new List<string> { "Tüm Bölgeler", "TR-ME", "EU", "NA", "AS" }, 0);
            regionDd.style.width = 135;
            regionDd.style.marginRight = 8;
            regionDd.RegisterValueChangedCallback(_ =>
            {
                _browserVm.RegionFilter = regionDd.index == 0 ? string.Empty : regionDd.value;
                RefreshServerBrowser();
            });

            var sortDd = new DropdownField(new List<string> { "Ping ↑", "Oyuncu ↓", "İsim A-Z", "Gün ↓" }, 0);
            sortDd.style.width = 120;
            sortDd.style.marginRight = 8;
            sortDd.RegisterValueChangedCallback(_ =>
            {
                _browserVm.SortColumn = (ServerSortColumn)Mathf.Clamp(sortDd.index, 0, 3);
                RefreshServerBrowser();
            });

            var hideFullToggle = new Toggle("Dolu Gizle") { value = false };
            hideFullToggle.style.marginRight = 8;
            hideFullToggle.RegisterValueChangedCallback(evt =>
            {
                _browserVm.HideFull = evt.newValue;
                RefreshServerBrowser();
            });

            var directField = new TextField { value = "127.0.0.1:7777" };
            directField.style.width = 160;
            directField.style.marginRight = 6;

            Button directJoin = StratocraftUiStyleHelper.CreateButton("Doğrudan Bağlan", () =>
            {
                if (ServerBrowserViewModel.TryValidateDirectAddress(directField.value, 7777, out string host, out int port, out string err))
                {
                    _nav.JoinServer(new JoinServerRequest { HostAddress = host, Port = port });
                }
                else
                {
                    _nav.ToastFeed.Publish(err, 3.5f, isWarning: true);
                }
            }, "primary", centered: true);
            directJoin.style.marginBottom = 0;
            directJoin.style.height = 30;

            filterBar.Add(searchField);
            filterBar.Add(regionDd);
            filterBar.Add(sortDd);
            filterBar.Add(hideFullToggle);
            filterBar.Add(directField);
            filterBar.Add(directJoin);

            // Sanallastirilmis liste + sag kural cekmecesi
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            body.style.minHeight = 0;

            VisualElement listPanel = StratocraftUiStyleHelper.CreatePanel(10f);
            listPanel.style.flexGrow = 1;
            listPanel.style.marginRight = 14;

            _serverListView.fixedItemHeight = 36f;
            _serverListView.selectionType = SelectionType.Single;
            _serverListView.style.flexGrow = 1;
            _serverListView.makeItem = MakeVirtualizedServerRow;
            _serverListView.bindItem = BindVirtualizedServerRow;
            _serverListView.selectionChanged += _ =>
            {
                _browserVm.SelectedFilteredIndex = _serverListView.selectedIndex;
                RebuildRuleDrawer();
            };

            listPanel.Add(_serverListView);

            _serverRuleDrawer.style.width = 330;
            _serverRuleDrawer.style.maxWidth = Length.Percent(36);

            body.Add(listPanel);
            body.Add(_serverRuleDrawer);

            var wrap = new VisualElement();
            wrap.style.flexGrow = 1;
            wrap.style.minHeight = 0;
            wrap.Add(topControls);
            wrap.Add(filterBar);
            wrap.Add(body);

            screen.Add(wrap);
            return screen;
        }

        private VisualElement MakeVirtualizedServerRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.paddingLeft = 8;
            row.style.paddingRight = 8;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = StratocraftUiStyleHelper.BorderSubtle;

            var star = new Label("☆") { name = "star" };
            star.style.width = 24;
            star.style.color = StratocraftUiStyleHelper.AccentAmber;

            var nameLbl = new Label { name = "name" };
            nameLbl.style.flexGrow = 1;
            nameLbl.style.color = StratocraftUiStyleHelper.TextPrimary;

            var playersLbl = new Label { name = "players" };
            playersLbl.style.width = 90;
            playersLbl.style.unityTextAlign = TextAnchor.MiddleRight;
            playersLbl.style.color = StratocraftUiStyleHelper.TextSecondary;

            var pingLbl = new Label { name = "ping" };
            pingLbl.style.width = 68;
            pingLbl.style.unityTextAlign = TextAnchor.MiddleRight;

            row.Add(star);
            row.Add(nameLbl);
            row.Add(playersLbl);
            row.Add(pingLbl);
            return row;
        }

        private void BindVirtualizedServerRow(VisualElement element, int index)
        {
            if (index < 0 || index >= _browserVm.FilteredCount)
            {
                return;
            }

            ServerBrowserEntry e = _browserVm.GetFilteredEntry(index);
            var star = element.Q<Label>("star");
            var nameLbl = element.Q<Label>("name");
            var playersLbl = element.Q<Label>("players");
            var pingLbl = element.Q<Label>("ping");

            star.text = _browserVm.IsFavorite(e.ServerId) ? "★" : "☆";
            nameLbl.text = (e.HasPassword ? "🔒 " : string.Empty) + e.Name + "  [" + e.Region + "]";
            playersLbl.text = e.QueueCount > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}/{1} (+{2})", e.CurrentPlayers, e.MaxPlayers, e.QueueCount)
                : string.Format(CultureInfo.InvariantCulture, "{0}/{1}", e.CurrentPlayers, e.MaxPlayers);
            pingLbl.text = e.PingMs.ToString(CultureInfo.InvariantCulture) + " ms";
            pingLbl.style.color = e.PingMs <= 60
                ? StratocraftUiStyleHelper.AccentEmerald
                : (e.PingMs <= 120 ? StratocraftUiStyleHelper.AccentAmber : StratocraftUiStyleHelper.AccentCrimson);
        }

        private void RebuildBrowserTabs()
        {
            _browserTabsStrip.Clear();
            (ServerBrowserTab tab, string label)[] tabs =
            {
                (ServerBrowserTab.Official, "Resmi"),
                (ServerBrowserTab.Community, "Topluluk"),
                (ServerBrowserTab.Modded, "Modlu"),
                (ServerBrowserTab.Favorites, "Favoriler"),
                (ServerBrowserTab.History, "Geçmiş"),
                (ServerBrowserTab.Lan, "LAN")
            };

            for (int i = 0; i < tabs.Length; i++)
            {
                ServerBrowserTab t = tabs[i].tab;
                _browserTabsStrip.Add(StratocraftUiStyleHelper.CreateTabButton(
                    tabs[i].label,
                    _browserVm.ActiveTab == t,
                    () =>
                    {
                        _browserVm.ActiveTab = t;
                        RefreshServerBrowser();
                    }));
            }
        }

        private void RebuildRuleDrawer()
        {
            _serverRuleDrawer.Clear();
            ServerBrowserEntry? selected = _browserVm.SelectedEntry;
            if (selected == null)
            {
                var empty = new Label("Kural ve Zero-Trust mod özetini görmek için bir sunucu seçin.");
                empty.style.whiteSpace = WhiteSpace.Normal;
                empty.style.color = StratocraftUiStyleHelper.TextSecondary;
                _serverRuleDrawer.Add(empty);
                return;
            }

            var title = new Label(selected.Name);
            title.style.fontSize = 16;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = StratocraftUiStyleHelper.TextPrimary;
            title.style.marginBottom = 6;

            var meta = new Label(string.Format(
                CultureInfo.InvariantCulture,
                "Bölge: {0}  ·  Gün: {1} ({2})\nSon Wipe: {3}\nÖlüm Kuralı: Mod-{4}  ·  PvP: {5}\nKurallar: {6}",
                selected.Region,
                selected.WorldDay,
                selected.SeasonName,
                selected.LastWipeLabel,
                (int)selected.DeathLootMode,
                selected.PvpMode,
                selected.RulesSummaryText));
            meta.style.whiteSpace = WhiteSpace.Normal;
            meta.style.color = StratocraftUiStyleHelper.TextSecondary;
            meta.style.marginBottom = 10;

            bool modOk = _browserVm.CheckModCompatibility(selected, string.Empty, out string modReason);
            Label modBadge = StratocraftUiStyleHelper.CreateBadge(
                modReason,
                modOk ? StratocraftUiStyleHelper.AccentEmerald : StratocraftUiStyleHelper.AccentCrimson);
            modBadge.style.marginBottom = 12;

            Button favBtn = StratocraftUiStyleHelper.CreateButton(
                _browserVm.IsFavorite(selected.ServerId) ? "★ Favorilerden Çıkar" : "☆ Favorilere Ekle",
                () =>
                {
                    _browserVm.ToggleFavorite(selected.ServerId);
                    RefreshServerBrowser();
                }, "default", centered: true);

            Button joinBtn = StratocraftUiStyleHelper.CreateButton("▶  Sunucuya Bağlan", () =>
            {
                _browserVm.RecordHistory(selected.ServerId);
                _nav.JoinServer(new JoinServerRequest
                {
                    HostAddress = selected.Address,
                    Port = selected.Port,
                    ServerName = selected.Name,
                    IsLanJoin = selected.Category == ServerBrowserTab.Lan
                });
            }, "primary", centered: true);

            _serverRuleDrawer.Add(title);
            _serverRuleDrawer.Add(meta);
            _serverRuleDrawer.Add(modBadge);
            _serverRuleDrawer.Add(favBtn);
            _serverRuleDrawer.Add(joinBtn);
        }

        private VisualElement BuildDedicatedScreen()
        {
            VisualElement screen = StratocraftUiStyleHelper.CreateScreenContainer(dimmedBackdrop: true);
            screen.Add(StratocraftUiStyleHelper.CreateHeaderBar(
                "Dedicated Sunucu Yapılandırma Sihirbazı",
                "ServerConfig.json + .env + saf ASCII start-dedicated.ps1/.sh (0 sabit mutlak yol)",
                () => _nav.NavigateBack()));

            var cols = new VisualElement();
            cols.style.flexDirection = FlexDirection.Row;
            cols.style.flexGrow = 1;
            cols.style.minHeight = 0;

            VisualElement form = StratocraftUiStyleHelper.CreatePanel(16f);
            form.style.flexGrow = 1;
            form.style.marginRight = 14;

            var nameField = new TextField("Sunucu Adı") { value = _dedicatedVm.Config.ServerName };
            nameField.RegisterValueChangedCallback(evt => _dedicatedVm.Mutate(c => c.ServerName = evt.newValue));
            form.Add(nameField);

            var saveDirField = new TextField("Göreli Kayıt Dizini") { value = _dedicatedVm.Config.SaveDirectoryRelative };
            saveDirField.RegisterValueChangedCallback(evt => _dedicatedVm.Mutate(c => c.SaveDirectoryRelative = evt.newValue));
            form.Add(saveDirField);

            form.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Maksimum Oyuncu", "Dedicated sunucu kapasitesi (2..1000)",
                _dedicatedVm.Config.MaxPlayers, 2, 1000, " kişi",
                v => _dedicatedVm.Mutate(c => c.MaxPlayers = v)));

            form.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Netcode UDP Portu", "Ana RUDP oyun portu",
                _dedicatedVm.Config.NetcodePort, 1024, 65534, string.Empty,
                v => _dedicatedVm.Mutate(c => c.NetcodePort = v)));

            form.Add(StratocraftUiStyleHelper.CreateArkIntSliderRow(
                "Voxel Stream Portu", "LZ4 chunk akış portu",
                _dedicatedVm.Config.VoxelStreamPort, 1025, 65535, string.Empty,
                v => _dedicatedVm.Mutate(c => c.VoxelStreamPort = v)));

            Button launchBtn = StratocraftUiStyleHelper.CreateButton("▶  Dedicated Sunucu Başlat / Paketi Uygula", () =>
            {
                _nav.LaunchDedicatedServer(_dedicatedVm.Config.Clone());
            }, "primary", centered: true);
            form.Add(launchBtn);

            VisualElement preview = StratocraftUiStyleHelper.CreatePanel(16f);
            preview.style.flexGrow = 1;
            _dedicatedCliPreview.style.marginBottom = 10;
            _dedicatedJsonPreview.style.flexGrow = 1;
            preview.Add(_dedicatedCliPreview);
            preview.Add(_dedicatedJsonPreview);

            cols.Add(form);
            cols.Add(preview);
            screen.Add(cols);
            return screen;
        }

        private void RefreshDedicatedPreviews()
        {
            _dedicatedCliPreview.SetValueWithoutNotify(_dedicatedVm.LatestPreview.CliPreview);
            _dedicatedJsonPreview.SetValueWithoutNotify(_dedicatedVm.LatestPreview.ServerConfigJson);
        }
    }
}
#endif
