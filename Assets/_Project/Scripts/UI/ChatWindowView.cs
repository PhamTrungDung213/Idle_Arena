using System;
using System.Collections.Generic;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Built-in Left-Side Full-Height Resizable Multi-Tab Chat Panel supporting Public ('Chung'),
    /// Spectator Inner Thoughts ('Nội tâm' with per-AI filter strip), and 1-on-1 Private tabs.
    /// Runs 100% inside Unity with zero external web browser / HTTP server overhead.
    /// </summary>
    public sealed class ChatWindowView : MonoBehaviour
    {
        [SerializeField] private FloatingWindowController _floatingWindow;
        [SerializeField] private Transform _tabBarContainer;
        [SerializeField] private ScrollRect _tabsScrollRect;
        [SerializeField] private Button _tabsScrollLeftButton;
        [SerializeField] private Button _tabsScrollRightButton;
        [SerializeField] private GameObject _thoughtFilterBar;
        [SerializeField] private Button[] _thoughtFilterButtons;
        [SerializeField] private Image[] _thoughtFilterImages;
        [SerializeField] private Transform _messagesContainer;
        [SerializeField] private ScrollRect _scrollRect;
        [SerializeField] private RectTransform _messagesScrollRectTransform;
        [SerializeField] private ChatTabButtonView _tabButtonPrefab;
        [SerializeField] private ChatMessageItemView _messageItemPrefab;
        [SerializeField] private Button _closeButton;

        private readonly Dictionary<string, ChatTabButtonView> _tabs = new();
        private readonly List<ChatMessageItemView> _rowPool = new();
        private readonly Dictionary<string, ChatMessageItemView> _activeRowsById = new();

        private string _activeChannelId = ChatManager.PublicChannelId;
        private int _thoughtFilterAiId = -1; // -1 = All AIs
        private bool _scrollDirty;
        private int _unreadWhileClosed;

        public bool IsOpen => _floatingWindow != null ? _floatingWindow.IsOpen : gameObject.activeSelf;
        public int UnreadWhileClosed => _unreadWhileClosed;
        public FloatingWindowController DockController => _floatingWindow;
        public float CurrentWidth => _floatingWindow != null ? _floatingWindow.CurrentDockedWidth : 0f;
        public event Action<int, bool> OnVisibilityOrUnreadChanged;

        public void Wire(
            FloatingWindowController floatingWindow,
            Transform tabBar, Transform msgContainer, ScrollRect scrollRect,
            ChatTabButtonView tabPrefab, ChatMessageItemView msgPrefab,
            Button closeBtn, Button unusedPopoutBtn = null,
            GameObject thoughtFilterBar = null, Button[] thoughtFilterBtns = null, Image[] thoughtFilterImgs = null,
            ScrollRect tabsScrollRect = null, Button tabsLeftBtn = null, Button tabsRightBtn = null)
        {
            _floatingWindow = floatingWindow;
            _tabBarContainer = tabBar;
            _tabsScrollRect = tabsScrollRect;
            _tabsScrollLeftButton = tabsLeftBtn;
            _tabsScrollRightButton = tabsRightBtn;
            _messagesContainer = msgContainer;
            _scrollRect = scrollRect;
            _messagesScrollRectTransform = scrollRect != null ? scrollRect.GetComponent<RectTransform>() : null;
            _tabButtonPrefab = tabPrefab;
            _messageItemPrefab = msgPrefab;
            _closeButton = closeBtn;
            _thoughtFilterBar = thoughtFilterBar;
            _thoughtFilterButtons = thoughtFilterBtns;
            _thoughtFilterImages = thoughtFilterImgs;
        }

        public void SetDockedWidth(float width)
        {
            _floatingWindow?.SetDockedWidth(width);
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<PrivateChannelOpenedEvent>(OnPrivateChannelOpened);
            bus.Subscribe<ChatMessagePostedEvent>(OnMessagePosted);
            bus.Subscribe<ChatMessageUpdatedEvent>(OnMessageUpdated);

            if (_closeButton != null) _closeButton.onClick.AddListener(CloseFloating);
            if (_tabsScrollLeftButton != null) _tabsScrollLeftButton.onClick.AddListener(ScrollTabsLeft);
            if (_tabsScrollRightButton != null) _tabsScrollRightButton.onClick.AddListener(ScrollTabsRight);

            if (_thoughtFilterButtons != null)
            {
                for (int i = 0; i < _thoughtFilterButtons.Length; i++)
                {
                    int filterAi = i - 1; // 0 -> -1 (All), 1..4 -> AiId 0..3
                    if (_thoughtFilterButtons[i] != null)
                    {
                        _thoughtFilterButtons[i].onClick.AddListener(() => SetThoughtFilter(filterAi));
                    }
                }
            }

            SyncTabsFromManager();
            UpdateThoughtFilterBarVisibility();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<PrivateChannelOpenedEvent>(OnPrivateChannelOpened);
            bus.Unsubscribe<ChatMessagePostedEvent>(OnMessagePosted);
            bus.Unsubscribe<ChatMessageUpdatedEvent>(OnMessageUpdated);

            if (_closeButton != null) _closeButton.onClick.RemoveListener(CloseFloating);
            if (_tabsScrollLeftButton != null) _tabsScrollLeftButton.onClick.RemoveListener(ScrollTabsLeft);
            if (_tabsScrollRightButton != null) _tabsScrollRightButton.onClick.RemoveListener(ScrollTabsRight);

            if (_thoughtFilterButtons != null)
            {
                for (int i = 0; i < _thoughtFilterButtons.Length; i++)
                {
                    if (_thoughtFilterButtons[i] != null) _thoughtFilterButtons[i].onClick.RemoveAllListeners();
                }
            }
        }

        private void Start()
        {
            SyncTabsFromManager();
            SelectChannel(ChatManager.PublicChannelId);
            // Open the built-in resizable left-side chat panel cleanly on start!
            SetFloatingOpen(true, playSound: false);
        }

        private void LateUpdate()
        {
            if (_scrollDirty && IsOpen && _scrollRect != null)
            {
                _scrollDirty = false;
                Canvas.ForceUpdateCanvases();
                _scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        public void ToggleFloatingOpen() => SetFloatingOpen(!IsOpen, playSound: true);
        public void CloseFloating() => SetFloatingOpen(false, playSound: true);

        public void SetFloatingOpen(bool open, bool playSound = false)
        {
            if (playSound) AudioManager.Instance?.PlayUiClick();
            if (_floatingWindow != null) _floatingWindow.SetOpen(open);

            if (open)
            {
                _unreadWhileClosed = 0;
                SyncTabsFromManager();
                UpdateThoughtFilterBarVisibility();
                RebuildVisibleMessages();
                _scrollDirty = true;
            }

            OnVisibilityOrUnreadChanged?.Invoke(_unreadWhileClosed, open);
        }

        public void SetThoughtFilter(int aiId)
        {
            AudioManager.Instance?.PlayTabSwitch();
            _thoughtFilterAiId = aiId;
            RefreshThoughtFilterVisuals();
            if (_activeChannelId == ChatManager.InnerThoughtChannelId)
            {
                RebuildVisibleMessages();
            }
        }

        private void SyncTabsFromManager()
        {
            if (!ChatManager.HasInstance) return;
            var channels = ChatManager.Instance.Channels;
            for (int i = 0; i < channels.Count; i++)
            {
                EnsureTab(channels[i].ChannelId, channels[i].DisplayTitle);
            }
            EnforceCoreTabOrder();
            RefreshTabHighlights();
        }

        private void EnsureTab(string channelId, string title)
        {
            if (_tabs.ContainsKey(channelId) || _tabButtonPrefab == null || _tabBarContainer == null) return;
            var tab = Instantiate(_tabButtonPrefab, _tabBarContainer);
            tab.gameObject.SetActive(true);
            tab.Bind(channelId, title, OnTabClicked);
            _tabs[channelId] = tab;
            EnforceCoreTabOrder();
        }

        /// <summary>
        /// Guarantees core tabs always stay pinned first in order: Chung (0), Nội tâm (1), Bình luận (2),
        /// with dynamic 1-on-1 private tabs strictly after them — regardless of event arrival order!
        /// </summary>
        private void EnforceCoreTabOrder()
        {
            int nextIndex = 0;
            if (_tabs.TryGetValue(ChatManager.PublicChannelId, out var pubTab) && pubTab != null)
                pubTab.transform.SetSiblingIndex(nextIndex++);
            if (_tabs.TryGetValue(ChatManager.InnerThoughtChannelId, out var thoughtTab) && thoughtTab != null)
                thoughtTab.transform.SetSiblingIndex(nextIndex++);
            if (_tabs.TryGetValue(ChatManager.CommentaryChannelId, out var commTab) && commTab != null)
                commTab.transform.SetSiblingIndex(nextIndex++);
        }

        private void OnTabClicked(string channelId)
        {
            AudioManager.Instance?.PlayTabSwitch();
            SelectChannel(channelId);
        }

        public void SelectChannel(string channelId)
        {
            _activeChannelId = channelId;
            if (ChatManager.HasInstance)
            {
                var ch = ChatManager.Instance.GetChannel(channelId);
                if (ch != null) ch.UnreadCount = 0;
            }

            UpdateThoughtFilterBarVisibility();
            RebuildVisibleMessages();
            RefreshTabHighlights();
        }

        private void UpdateThoughtFilterBarVisibility()
        {
            bool isThoughtTab = _activeChannelId == ChatManager.InnerThoughtChannelId;
            if (_thoughtFilterBar != null)
            {
                _thoughtFilterBar.SetActive(isThoughtTab);
            }

            if (_messagesScrollRectTransform != null)
            {
                _messagesScrollRectTransform.offsetMax = new Vector2(-11f, isThoughtTab ? -82f : -58f);
            }

            RefreshThoughtFilterVisuals();
        }

        private void ScrollTabsLeft()
        {
            if (_tabsScrollRect == null) return;
            AudioManager.Instance?.PlayUiClick();
            _tabsScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(_tabsScrollRect.horizontalNormalizedPosition - 0.45f);
        }

        private void ScrollTabsRight()
        {
            if (_tabsScrollRect == null) return;
            AudioManager.Instance?.PlayUiClick();
            _tabsScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(_tabsScrollRect.horizontalNormalizedPosition + 0.45f);
        }

        private void RefreshThoughtFilterVisuals()
        {
            if (_thoughtFilterImages == null) return;
            Color selCol = new Color(0.86f, 0.72f, 1.00f, 1f);
            Color idleCol = new Color(0.62f, 0.56f, 0.72f, 0.90f);
            for (int i = 0; i < _thoughtFilterImages.Length; i++)
            {
                if (_thoughtFilterImages[i] != null)
                {
                    int targetAi = i - 1;
                    _thoughtFilterImages[i].color = targetAi == _thoughtFilterAiId ? selCol : idleCol;
                }
            }
        }

        private bool MatchesCurrentFilter(ChatMessage msg)
        {
            if (_activeChannelId != ChatManager.InnerThoughtChannelId) return true;
            return _thoughtFilterAiId < 0 || msg.SenderAiId == _thoughtFilterAiId;
        }

        private void RebuildVisibleMessages()
        {
            foreach (var kv in _activeRowsById)
            {
                kv.Value.gameObject.SetActive(false);
                _rowPool.Add(kv.Value);
            }
            _activeRowsById.Clear();

            if (!ChatManager.HasInstance) return;
            var channel = ChatManager.Instance.GetChannel(_activeChannelId);
            if (channel == null) return;

            int shown = 0;
            int start = Mathf.Max(0, channel.Messages.Count - 60);
            for (int i = start; i < channel.Messages.Count; i++)
            {
                var msg = channel.Messages[i];
                if (!MatchesCurrentFilter(msg)) continue;
                SpawnMessageRow(msg);
                if (++shown >= 45) break;
            }
            _scrollDirty = true;
        }

        private void SpawnMessageRow(ChatMessage msg)
        {
            if (_messageItemPrefab == null || _messagesContainer == null) return;

            ChatMessageItemView row;
            if (_rowPool.Count > 0)
            {
                row = _rowPool[_rowPool.Count - 1];
                _rowPool.RemoveAt(_rowPool.Count - 1);
            }
            else
            {
                row = Instantiate(_messageItemPrefab, _messagesContainer);
            }

            row.transform.SetAsLastSibling();
            row.Bind(msg);
            _activeRowsById[msg.MessageId] = row;
        }

        private void OnPrivateChannelOpened(PrivateChannelOpenedEvent e)
        {
            SyncTabsFromManager();
            EnsureTab(e.ChannelId, e.DisplayTitle);
            RefreshTabHighlights();
        }

        private void OnMessagePosted(ChatMessagePostedEvent e)
        {
            if (!ChatManager.HasInstance) return;
            var ch = ChatManager.Instance.GetChannel(e.ChannelId);
            if (ch == null) return;

            if (!_tabs.ContainsKey(ChatManager.CommentaryChannelId))
            {
                SyncTabsFromManager();
            }
            EnsureTab(ch.ChannelId, ch.DisplayTitle);

            if (!IsOpen)
            {
                // Private inner thoughts and restored history stay quiet on the TopBar badge; only live spoken dialogue pings unread!
                if (!e.IsRestoredHistory && e.ChannelType != ChatChannelType.InnerThought)
                {
                    _unreadWhileClosed = Mathf.Min(99, _unreadWhileClosed + 1);
                    OnVisibilityOrUnreadChanged?.Invoke(_unreadWhileClosed, false);
                }
                RefreshTabHighlights();
                return;
            }

            if (e.ChannelId == _activeChannelId)
            {
                ch.UnreadCount = 0;
                if (ch.Messages.Count > 0)
                {
                    var latest = ch.Messages[ch.Messages.Count - 1];
                    if (MatchesCurrentFilter(latest))
                    {
                        SpawnMessageRow(latest);
                        _scrollDirty = true;
                    }
                }
            }

            RefreshTabHighlights();
        }

        private void OnMessageUpdated(ChatMessageUpdatedEvent e)
        {
            if (_activeRowsById.TryGetValue(e.MessageId, out var row))
            {
                row.RefreshVisual();
            }
        }

        private void RefreshTabHighlights()
        {
            if (!ChatManager.HasInstance) return;
            foreach (var kv in _tabs)
            {
                var ch = ChatManager.Instance.GetChannel(kv.Key);
                if (ch != null)
                {
                    bool selected = kv.Key == _activeChannelId;
                    kv.Value.SetState(selected, selected ? 0 : ch.UnreadCount);
                }
            }
        }
    }
}
