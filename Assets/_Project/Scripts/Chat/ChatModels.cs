using System;
using System.Collections.Generic;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Chat
{
    [Serializable]
    public sealed class ChatMessage
    {
        public string MessageId;
        public string ChannelId;
        public ChatChannelType ChannelType;
        public int SenderAiId;
        public string SenderName;
        public Color SenderColor;
        public string Text;
        public string OriginalText;
        public string Timestamp;
        public ChatMessageStatus Status;
        public bool HasTradeCard;
        public string TradeSummary;
    }

    public sealed class ChatChannel
    {
        public string ChannelId { get; }
        public ChatChannelType ChannelType { get; }
        public string DisplayTitle { get; }
        public int[] ParticipantAiIds { get; }
        public List<ChatMessage> Messages { get; } = new();
        public int UnreadCount { get; set; }

        public ChatChannel(string id, ChatChannelType type, string title, int[] participants)
        {
            ChannelId = id;
            ChannelType = type;
            DisplayTitle = title;
            ParticipantAiIds = participants;
        }
    }
}
