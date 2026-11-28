using System;
using UnityEngine;
using UnityEngine.Events;

namespace WWChat
{
    [Serializable]
    public sealed class ChatUnreadCountEvent : UnityEvent<int> { }

    [Serializable]
    public sealed class ChatSignalUnityEvent : UnityEvent<string, string> { }

    /// <summary>
    /// Scene MonoBehaviour host for ChatService: drives Tick(), plays notification/message audio,
    /// triggers auto-deliver threads on start, and exposes UnityEvents for desktop icon red-dot badges.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("WWChat/Chat Controller")]
    public sealed class ChatController : MonoBehaviour
    {
        [SerializeField] private ChatDatabase _database;
        [SerializeField, Tooltip("Optional MonoBehaviour implementing IChatExternalContext.")]
        private MonoBehaviour _externalContextSource;
        [SerializeField, Tooltip("Optional MonoBehaviour implementing IChatClock.")]
        private MonoBehaviour _clockSource;
        [SerializeField] private bool _autoDeliverOnStart = true;
        [SerializeField] private float _playerReadReceiptDelay = 0.45f;

        [Header("Optional Audio")]
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _defaultIncomingSound;
        [SerializeField] private AudioClip _defaultOutgoingSound;

        [Header("Events")]
        [SerializeField] private ChatUnreadCountEvent _onTotalUnreadChanged = new ChatUnreadCountEvent();
        [SerializeField] private ChatSignalUnityEvent _onSignalEmitted = new ChatSignalUnityEvent();

        private int _lastReportedUnread = -1;

        public ChatService Service { get; private set; }
        public event Action ServiceChanged;

        private void Awake()
        {
            if (Service == null && _database != null)
            {
                var service = new ChatService(
                    _database,
                    _externalContextSource as IChatExternalContext,
                    _clockSource as IChatClock);
                service.PlayerReadReceiptDelay = Mathf.Max(0f, _playerReadReceiptDelay);
                service.AutoDeliverCheckInterval = _autoDeliverOnStart ? 1f : 0f;
                UseService(service);
            }
        }

        private void Start()
        {
            if (_autoDeliverOnStart && Service != null)
                Service.CheckAutoDeliverThreads();
            NotifyUnreadIfChanged();
        }

        private void Update()
        {
            Service?.Tick(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            UnsubscribeService();
        }

        public void UseService(ChatService service)
        {
            if (service == null)
                throw new ArgumentNullException(nameof(service));
            if (ReferenceEquals(Service, service))
                return;

            UnsubscribeService();
            Service = service;
            Service.ChannelsChanged += OnChannelsChanged;
            Service.MessageReceived += OnMessageReceived;
            Service.SoundRequested += OnSoundRequested;
            Service.SignalEmitted += OnSignal;
            NotifyUnreadIfChanged();
            ServiceChanged?.Invoke();
        }

        public bool StartThread(string threadId, bool force = false) =>
            Service != null && Service.TryStartThread(threadId, force);

        public void CheckAutoDeliver() => Service?.CheckAutoDeliverThreads();

        private void UnsubscribeService()
        {
            if (Service == null)
                return;

            Service.ChannelsChanged -= OnChannelsChanged;
            Service.MessageReceived -= OnMessageReceived;
            Service.SoundRequested -= OnSoundRequested;
            Service.SignalEmitted -= OnSignal;
            Service = null;
        }

        private void OnChannelsChanged() => NotifyUnreadIfChanged();

        private void NotifyUnreadIfChanged()
        {
            int unread = Service?.TotalUnreadCount ?? 0;
            if (unread == _lastReportedUnread)
                return;

            _lastReportedUnread = unread;
            _onTotalUnreadChanged?.Invoke(unread);
        }

        private void OnMessageReceived(ChatChannelState state, ChatRuntimeMessage msg)
        {
            if (_audioSource == null || msg == null || msg.Kind == ChatMessageKind.SystemNotice)
                return;

            var clip = msg.IsFromPlayer ? _defaultOutgoingSound : _defaultIncomingSound;
            if (clip != null)
                _audioSource.PlayOneShot(clip);
        }

        private void OnSoundRequested(ChatChannelState state, AudioClip clip)
        {
            if (_audioSource != null && clip != null)
                _audioSource.PlayOneShot(clip);
        }

        private void OnSignal(string key, string payload, ChatChannel channel)
        {
            _onSignalEmitted?.Invoke(key, payload);
        }
    }
}
