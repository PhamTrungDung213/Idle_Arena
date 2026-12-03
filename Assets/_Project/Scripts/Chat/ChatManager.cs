using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.AI.Intent;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.Chat
{
    /// <summary>
    /// Singleton managing Public, Spectator InnerThought ('Nội tâm'), and dynamic 1-on-1 Private Chat tabs,
    /// message recall/deletion, O(1) 120-message rolling caps, and zero-interruption runtime Hot-Swapping
    /// between Offline Built-In, Local Model (Ollama/LM Studio), and External API Key providers.
    /// </summary>
    public sealed class ChatManager : MonoSingleton<ChatManager>, IRawLlmCompleter
    {
        public const string PublicChannelId = "public";
        public const string InnerThoughtChannelId = "thoughts";
        public const string CommentaryChannelId = "commentary";
        public const int MaxMessagesPerChannel = 120;

        private struct PendingMessageAction
        {
            public string MessageId;
            public ChatMessageStatus TargetStatus;
            public float RemainingSeconds;
        }

        private readonly Dictionary<string, ChatChannel> _channels = new();
        private readonly List<ChatChannel> _channelOrder = new();
        private readonly Dictionary<string, ChatMessage> _messageLookup = new();
        private readonly List<PendingMessageAction> _pendingActions = new(16);

        private ProceduralVietnameseDialogueProvider _offlineProvider;
        private OllamaDialogueProvider _localProvider;
        private ExternalApiKeyDialogueProvider _externalApiProvider;
        private IAIDialogueProvider _activeProvider;
        private AIArena.AI.AIChronicleStore _chronicle;
        private int _providerEpoch;
        private int _messageSeq;
        private bool _suppressChronicleRecording;

        public IReadOnlyList<ChatChannel> Channels => _channelOrder;
        public DialogueBackendMode ActiveBackendMode { get; private set; } = DialogueBackendMode.OfflineVietnamese;
        public string ActiveProviderName => _activeProvider != null ? _activeProvider.ProviderName : "Nội bộ (Offline)";
        public int ProviderEpoch => _providerEpoch;
        public bool SpectatorRevealRecalled { get; set; } = true;

        public bool IsLlmAvailable =>
            (ActiveBackendMode == DialogueBackendMode.LocalModel && _localProvider != null) ||
            (ActiveBackendMode == DialogueBackendMode.ExternalApiKey && _externalApiProvider != null && _externalApiProvider.CanSendNow);

        public Task<string> CompleteRawPromptAsync(string prompt, float timeoutSeconds, float temperature, int maxTokens, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return Task.FromResult<string>(null);
            if (ActiveBackendMode == DialogueBackendMode.LocalModel && _localProvider != null)
            {
                return _localProvider.CompleteRawPromptAsync(prompt, timeoutSeconds, temperature, maxTokens, ct);
            }
            if (ActiveBackendMode == DialogueBackendMode.ExternalApiKey && _externalApiProvider != null && _externalApiProvider.CanSendNow)
            {
                return _externalApiProvider.CompleteRawPromptAsync(prompt, timeoutSeconds, temperature, maxTokens, ct);
            }
            return Task.FromResult<string>(null);
        }

        public void AttachChronicle(AIArena.AI.AIChronicleStore chronicle)
        {
            _chronicle = chronicle;
        }

        /// <summary>
        /// Restores up to maxPerChannel recent Public & InnerThought lines from the Lifetime Chronicle
        /// so reopening the game picks up the conversation smoothly after a subtle '— Phiên trước —' divider.
        /// </summary>
        public int RestoreRecentHistoryFromChronicle(int maxPerChannel = 40)
        {
            if (_chronicle == null) return 0;
            _chronicle.ReadRecentChatTail(maxPerChannel, out var pubTail, out var thoughtTail);
            int restored = 0;

            _suppressChronicleRecording = true;
            try
            {
                if (pubTail.Count > 0)
                {
                    for (int i = 0; i < pubTail.Count; i++)
                    {
                        var r = pubTail[i];
                        if (r.Text == "— Phiên trước —") continue;
                        if (r.AiId >= 0 && AIMindPromptHelper.IsSilenceMarker(r.Text)) continue;
                        Color col = ParseHexOrDefault(r.SenderColorHex, new Color(0.92f, 0.80f, 0.51f));
                        PostRawMessage(PublicChannelId, r.AiId, r.SenderName ?? string.Empty, col, r.Text, timestampOverride: r.Timestamp, isRestoredHistory: true);
                        restored++;
                    }
                    PostRawMessage(PublicChannelId, -1, string.Empty, new Color(0.72f, 0.66f, 0.55f), "— Phiên trước —", isRestoredHistory: true);
                }

                if (thoughtTail.Count > 0)
                {
                    for (int i = 0; i < thoughtTail.Count; i++)
                    {
                        var r = thoughtTail[i];
                        if (string.IsNullOrWhiteSpace(r.Text) || r.Text == "— Phiên trước —") continue;
                        Color col = ParseHexOrDefault(r.SenderColorHex, new Color(0.82f, 0.77f, 0.92f));
                        PostRawMessage(InnerThoughtChannelId, r.AiId, r.SenderName ?? "AI", col, r.Text, timestampOverride: r.Timestamp, isRestoredHistory: true);
                        restored++;
                    }
                    PostRawMessage(InnerThoughtChannelId, -1, string.Empty, new Color(0.68f, 0.62f, 0.82f), "— Phiên trước —", isRestoredHistory: true);
                }
            }
            finally
            {
                _suppressChronicleRecording = false;
            }

            return restored;
        }

        private static Color ParseHexOrDefault(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out Color c))
                return c;
            return fallback;
        }

        public void Initialize(DialogueBankSO bank, OllamaConfig ollamaConfig, DialogueBackendMode mode)
        {
            _channels.Clear();
            _channelOrder.Clear();
            _messageLookup.Clear();
            _pendingActions.Clear();

            var publicChannel = new ChatChannel(PublicChannelId, ChatChannelType.Public, "Chung", new[] { 0, 1, 2, 3 });
            _channels[PublicChannelId] = publicChannel;
            _channelOrder.Add(publicChannel);

            var thoughtChannel = new ChatChannel(InnerThoughtChannelId, ChatChannelType.InnerThought, "Nội tâm", new[] { 0, 1, 2, 3 });
            _channels[InnerThoughtChannelId] = thoughtChannel;
            _channelOrder.Add(thoughtChannel);

            var commentaryChannel = new ChatChannel(CommentaryChannelId, ChatChannelType.Commentary, "Bình luận", new[] { 0, 1, 2, 3 });
            _channels[CommentaryChannelId] = commentaryChannel;
            _channelOrder.Add(commentaryChannel);

            _offlineProvider = new ProceduralVietnameseDialogueProvider(bank);
            _localProvider = new OllamaDialogueProvider(ollamaConfig, _offlineProvider);
            _externalApiProvider = new ExternalApiKeyDialogueProvider(_offlineProvider);
            SetDialogueBackend(mode);
        }

        public void ApplyAiSettings(UserSettingsData settings)
        {
            if (settings == null) return;
            settings.NormalizeLegacyAiFields();

            if (_offlineProvider == null)
            {
                _offlineProvider = new ProceduralVietnameseDialogueProvider(null);
            }
            if (_localProvider == null)
            {
                _localProvider = new OllamaDialogueProvider(null, _offlineProvider);
            }
            if (_externalApiProvider == null)
            {
                _externalApiProvider = new ExternalApiKeyDialogueProvider(_offlineProvider);
            }

            _localProvider.Configure(
                settings.LocalProtocol,
                settings.LocalModelUrl,
                settings.LocalModelName,
                settings.LocalTimeoutSeconds,
                settings.LocalTemperature,
                settings.FallbackToOfflineOnError);

            _externalApiProvider.Configure(
                settings.ExternalPreset,
                settings.ExternalApiUrl,
                settings.ExternalApiModel,
                settings.ExternalApiKey,
                settings.ExternalTimeoutSeconds,
                settings.ExternalTemperature,
                settings.ExternalMinIntervalSeconds,
                settings.FallbackToOfflineOnError);

            SwapActiveBackend(settings.DialogueBackend);
        }

        public void SetDialogueBackend(DialogueBackendMode mode, string ollamaUrl = null, string ollamaModel = null)
        {
            if (_localProvider != null && (!string.IsNullOrEmpty(ollamaUrl) || !string.IsNullOrEmpty(ollamaModel)))
            {
                _localProvider.SetOverrides(ollamaUrl, ollamaModel);
            }
            SwapActiveBackend(mode);
        }

        private void SwapActiveBackend(DialogueBackendMode mode)
        {
            ActiveBackendMode = mode;
            _providerEpoch++;

            _activeProvider = mode switch
            {
                DialogueBackendMode.LocalModel when _localProvider != null => _localProvider,
                DialogueBackendMode.ExternalApiKey when _externalApiProvider != null => _externalApiProvider,
                _ => _offlineProvider
            };

            EventBus.Instance.Publish(new DialogueBackendChangedEvent { BackendMode = mode });
        }

        public static Task<ProviderConnectionTestResult> TestProviderConnectionAsync(UserSettingsData draftSettings)
        {
            if (draftSettings == null)
            {
                return Task.FromResult(new ProviderConnectionTestResult
                {
                    Success = false,
                    Message = "Thiếu cấu hình."
                });
            }

            draftSettings.NormalizeLegacyAiFields();
            return draftSettings.DialogueBackend switch
            {
                DialogueBackendMode.LocalModel => OllamaDialogueProvider.TestConnectionAsync(
                    draftSettings.LocalProtocol,
                    draftSettings.LocalModelUrl,
                    draftSettings.LocalModelName,
                    draftSettings.LocalTimeoutSeconds),
                DialogueBackendMode.ExternalApiKey => ExternalApiKeyDialogueProvider.TestConnectionAsync(
                    draftSettings.ExternalPreset,
                    draftSettings.ExternalApiUrl,
                    draftSettings.ExternalApiModel,
                    draftSettings.ExternalApiKey,
                    draftSettings.ExternalTimeoutSeconds),
                _ => Task.FromResult(new ProviderConnectionTestResult
                {
                    Success = true,
                    LatencyMs = 0,
                    Message = "Chế độ Nội bộ (Offline) luôn sẵn sàng — 0% VRAM."
                })
            };
        }

        public ChatChannel GetChannel(string channelId)
        {
            return _channels.TryGetValue(channelId, out var ch) ? ch : null;
        }

        public ChatChannel GetOrCreatePrivateChannel(int aiA, string nameA, int aiB, string nameB)
        {
            int min = Mathf.Min(aiA, aiB);
            int max = Mathf.Max(aiA, aiB);
            string id = $"priv_{min}_{max}";
            if (_channels.TryGetValue(id, out var existing)) return existing;

            string title = aiA < aiB ? $"{nameA} · {nameB}" : $"{nameB} · {nameA}";
            var channel = new ChatChannel(id, ChatChannelType.Private, title, new[] { min, max });
            _channels[id] = channel;
            _channelOrder.Add(channel);

            EventBus.Instance.Publish(new PrivateChannelOpenedEvent
            {
                ChannelId = id,
                AiIdA = min,
                AiIdB = max,
                DisplayTitle = title
            });

            return channel;
        }

        /// <summary>
        /// Posts a subtle diegetic narrator line (no loud "HỆ THỐNG:" prefix) for major milestones only.
        /// </summary>
        public void PostCommentaryMessage(string commentatorName, string text, Color color)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            PostRawMessage(CommentaryChannelId, -1, string.IsNullOrEmpty(commentatorName) ? "Bình Luận Viên" : commentatorName, color, text);
        }

        public void PostSystemMessage(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            PostRawMessage(PublicChannelId, -1, string.Empty, new Color(0.92f, 0.80f, 0.51f), text, false, null);
        }

        public void PostInnerThoughtDirect(int senderAiId, string senderName, Color senderColor, string thought)
        {
            if (string.IsNullOrWhiteSpace(thought)) return;
            if (SectionController.HasInstance && SectionController.Instance.MemoryStore != null)
            {
                SectionController.Instance.MemoryStore.RecordInnerThought(senderAiId, thought);
            }
            PostRawMessage(InnerThoughtChannelId, senderAiId, senderName, senderColor, thought, false, null);
        }

        public void PostGeneratedMessageAsync(
            string channelId,
            DialogueContext ctx,
            Color senderColor,
            bool hasTradeCard = false,
            string tradeSummary = null,
            float recallChance = 0f,
            float deleteChance = 0f)
        {
            _ = PostGeneratedMessageSafeAsync(channelId, ctx, senderColor, hasTradeCard, tradeSummary, recallChance, deleteChance);
        }

        private async Task PostGeneratedMessageSafeAsync(
            string channelId,
            DialogueContext ctx,
            Color senderColor,
            bool hasTradeCard,
            string tradeSummary,
            float recallChance,
            float deleteChance)
        {
            int capturedEpoch = _providerEpoch;
            IAIDialogueProvider provider = _activeProvider ?? _offlineProvider;
            if (provider == null) return;

            try
            {
                DialogueTurnResult turn = await provider.GenerateTurnAsync(ctx);
                if (this == null || !isActiveAndEnabled) return;

                // Discard stale async results if user hot-swapped AI mode mid-request
                if (capturedEpoch != _providerEpoch) return;

                // 1. Private Inner Thought -> strictly hidden from other AIs, posted to Spectator 'Nội tâm' tab
                if (!string.IsNullOrWhiteSpace(turn.InnerThought))
                {
                    PostInnerThoughtDirect(ctx.SenderAiId, ctx.SenderName, senderColor, turn.InnerThought);
                }

                // 2. Spoken line -> only posted when the AI consciously chooses to speak (never spam "...")
                if (turn.ChoseSilence || string.IsNullOrWhiteSpace(turn.SpokenLine) || AIMindPromptHelper.IsSilenceMarker(turn.SpokenLine))
                {
                    return;
                }

                ChatMessage msg = PostRawMessage(channelId, ctx.SenderAiId, ctx.SenderName, senderColor, turn.SpokenLine, hasTradeCard, tradeSummary);
                if (msg == null) return;

                float roll = UnityEngine.Random.value;
                if (recallChance > 0f && roll < recallChance)
                {
                    ScheduleDelayedAction(msg.MessageId, ChatMessageStatus.Recalled, UnityEngine.Random.Range(2.0f, 4.2f));
                }
                else if (deleteChance > 0f && roll < recallChance + deleteChance)
                {
                    ScheduleDelayedAction(msg.MessageId, ChatMessageStatus.Deleted, UnityEngine.Random.Range(2.5f, 5.0f));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ChatManager] Mind turn handled safely: {ex.Message}");
            }
        }

        public ChatMessage PostRawMessage(
            string channelId,
            int senderAiId,
            string senderName,
            Color senderColor,
            string text,
            bool hasTradeCard = false,
            string tradeSummary = null,
            string timestampOverride = null,
            bool isRestoredHistory = false)
        {
            if (!_channels.TryGetValue(channelId, out var channel))
            {
                channel = _channels.TryGetValue(PublicChannelId, out var pub) ? pub : null;
                if (channel == null) return null;
            }

            if (string.IsNullOrWhiteSpace(text)) return null;
            // Never print pure silence markers ("...", "IM_LANG") as spoken dialogue!
            if (senderAiId >= 0 && channel.ChannelType != ChatChannelType.InnerThought && AIMindPromptHelper.IsSilenceMarker(text))
            {
                return null;
            }

            string msgId = $"msg_{++_messageSeq}";
            var msg = new ChatMessage
            {
                MessageId = msgId,
                ChannelId = channel.ChannelId,
                ChannelType = channel.ChannelType,
                SenderAiId = senderAiId,
                SenderName = senderName,
                SenderColor = senderColor,
                Text = text,
                OriginalText = text,
                Timestamp = !string.IsNullOrEmpty(timestampOverride) ? timestampOverride : DateTime.Now.ToString("HH:mm:ss"),
                Status = ChatMessageStatus.Active,
                HasTradeCard = hasTradeCard,
                TradeSummary = tradeSummary
            };

            channel.Messages.Add(msg);
            if (channel.Messages.Count > MaxMessagesPerChannel)
            {
                var oldest = channel.Messages[0];
                channel.Messages.RemoveAt(0);
                _messageLookup.Remove(oldest.MessageId);
            }

            if (!isRestoredHistory)
            {
                channel.UnreadCount++;
            }
            _messageLookup[msgId] = msg;

            if (!_suppressChronicleRecording && _chronicle != null && _chronicle.Enabled)
            {
                ChronicleEntryKind kind = senderAiId < 0
                    ? ChronicleEntryKind.Narrator
                    : (channel.ChannelType == ChatChannelType.InnerThought
                        ? ChronicleEntryKind.Thought
                        : ChronicleEntryKind.Spoken);

                _chronicle.Append(new AIArena.AI.ChronicleRecord
                {
                    Timestamp = msg.Timestamp,
                    Section = SectionController.HasInstance ? SectionController.Instance.SectionNumber : 1,
                    Round = SectionController.HasInstance ? SectionController.Instance.RoundNumber : 1,
                    AiId = senderAiId,
                    SenderName = senderName,
                    SenderColorHex = "#" + ColorUtility.ToHtmlStringRGB(senderColor),
                    Kind = kind,
                    ChannelId = channel.ChannelId,
                    EmotionalWeight = kind == ChronicleEntryKind.Thought ? 0.35f : 0.1f,
                    Text = text
                });
            }

            EventBus.Instance.Publish(new ChatMessagePostedEvent
            {
                ChannelId = msg.ChannelId,
                ChannelType = msg.ChannelType,
                MessageId = msg.MessageId,
                SenderAiId = msg.SenderAiId,
                Text = msg.Text,
                OriginalText = msg.OriginalText,
                Status = msg.Status,
                HasTradeCard = msg.HasTradeCard,
                TradeSummary = msg.TradeSummary,
                IsRestoredHistory = isRestoredHistory
            });

            return msg;
        }

        public void RecallMessage(string messageId)
        {
            if (!_messageLookup.TryGetValue(messageId, out var msg)) return;
            if (msg.Status != ChatMessageStatus.Active) return;

            msg.Status = ChatMessageStatus.Recalled;
            msg.Text = $"<i>{msg.SenderName} đã thu hồi lời nói</i>";

            EventBus.Instance.Publish(new ChatMessageUpdatedEvent
            {
                ChannelId = msg.ChannelId,
                MessageId = msg.MessageId,
                NewStatus = ChatMessageStatus.Recalled,
                DisplayText = msg.Text
            });
        }

        public void DeleteMessage(string messageId)
        {
            if (!_messageLookup.TryGetValue(messageId, out var msg)) return;
            if (msg.Status == ChatMessageStatus.Deleted) return;

            msg.Status = ChatMessageStatus.Deleted;
            msg.Text = $"<i>Lời nói của {msg.SenderName} đã bị xóa</i>";

            EventBus.Instance.Publish(new ChatMessageUpdatedEvent
            {
                ChannelId = msg.ChannelId,
                MessageId = msg.MessageId,
                NewStatus = ChatMessageStatus.Deleted,
                DisplayText = msg.Text
            });
        }

        private void ScheduleDelayedAction(string messageId, ChatMessageStatus targetStatus, float delaySeconds)
        {
            _pendingActions.Add(new PendingMessageAction
            {
                MessageId = messageId,
                TargetStatus = targetStatus,
                RemainingSeconds = delaySeconds
            });
        }

        private void Update()
        {
            if (_pendingActions.Count == 0) return;

            float dt = Time.deltaTime;
            for (int i = _pendingActions.Count - 1; i >= 0; i--)
            {
                var item = _pendingActions[i];
                item.RemainingSeconds -= dt;
                if (item.RemainingSeconds <= 0f)
                {
                    _pendingActions.RemoveAt(i);
                    if (item.TargetStatus == ChatMessageStatus.Recalled) RecallMessage(item.MessageId);
                    else if (item.TargetStatus == ChatMessageStatus.Deleted) DeleteMessage(item.MessageId);
                }
                else
                {
                    _pendingActions[i] = item;
                }
            }
        }

        protected override void OnDestroy()
        {
            _pendingActions.Clear();
            base.OnDestroy();
        }
    }
}
