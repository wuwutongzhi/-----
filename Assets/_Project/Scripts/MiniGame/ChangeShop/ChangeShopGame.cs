using System;
using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.ChangeShop
{
    public sealed class ChangeShopGame : MonoBehaviour
    {
        private const int CoinTypes = 4;
        private const int TraySlots = 4;
        private const string InitialHint = "选硬币放上托盘，点托盘里的硬币可退回。";

        private readonly struct Order
        {
            public readonly int Amount;
            public readonly int CoinCount;
            public readonly int[] Stock;

            public Order(int amount, int coinCount, int[] stock)
            {
                Amount = amount;
                CoinCount = coinCount;
                Stock = stock;
            }
        }

        private static readonly int[] Denominations = { 1, 2, 5, 10 };
        private static readonly Order[] Orders =
        {
            new(7, 2, new[] { 3, 2, 1, 0 }),
            new(8, 3, new[] { 2, 2, 2, 0 }),
            new(17, 4, new[] { 2, 2, 2, 1 })
        };

        [SerializeField] private Button[] _coinButtons;
        [SerializeField] private Button[] _slotButtons;
        [SerializeField] private Sprite[] _coinSprites;
        [SerializeField] private Image[] _slotCoins;
        [SerializeField] private TMP_Text[] _stockTexts;
        [SerializeField] private TMP_Text _orderText;
        [SerializeField] private TMP_Text _targetText;
        [SerializeField] private TMP_Text _totalText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _confirmButton;

        private readonly int[] _stock = new int[CoinTypes];
        private readonly List<int> _tray = new(TraySlots);
        private MiniGameWindow _window;
        private TMP_Text _confirmLabel;
        private int _orderIndex;
        private int _totalAmount;
        private bool _orderComplete;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _confirmLabel = _confirmButton.GetComponentInChildren<TMP_Text>(true);
            for (int index = 0; index < CoinTypes; index++)
            {
                int coin = index;
                _coinButtons[coin].onClick.AddListener(() => TakeCoin(coin));
            }

            for (int index = 0; index < TraySlots; index++)
            {
                int slot = index;
                _slotButtons[slot].onClick.AddListener(() => ReturnCoin(slot));
            }

            _confirmButton.onClick.AddListener(ConfirmOrContinue);
            LoadOrder(0);
        }

        private void LoadOrder(int index)
        {
            Order order = Orders[index];
            _orderIndex = index;
            _orderComplete = false;
            _totalAmount = 0;
            _tray.Clear();
            Array.Copy(order.Stock, _stock, CoinTypes);
            _orderText.SetText("第 {0} / {1} 单", _orderIndex + 1, Orders.Length);
            _targetText.SetText("找零 {0} 元，正好 {1} 枚", order.Amount, order.CoinCount);
            _statusText.SetText(InitialHint);
            _confirmLabel.SetText("确认找零");
            _confirmButton.interactable = true;
            RenderTray();
        }

        private void TakeCoin(int coin)
        {
            Order order = Orders[_orderIndex];
            if (_orderComplete || !_window.IsFrontmost || _stock[coin] == 0 || _tray.Count >= order.CoinCount)
                return;

            _stock[coin]--;
            _tray.Add(coin);
            _totalAmount += Denominations[coin];
            _statusText.SetText(_tray.Count == order.CoinCount ? "托盘已满，可确认或退回硬币。" : InitialHint);
            RenderTray();
        }

        private void ReturnCoin(int slot)
        {
            if (_orderComplete || !_window.IsFrontmost || slot >= _tray.Count)
                return;

            int coin = _tray[slot];
            _tray.RemoveAt(slot);
            _stock[coin]++;
            _totalAmount -= Denominations[coin];
            _statusText.SetText(InitialHint);
            RenderTray();
        }

        private void ConfirmOrContinue()
        {
            if (!_window.IsFrontmost)
                return;
            if (_orderComplete)
            {
                LoadOrder((_orderIndex + 1) % Orders.Length);
                return;
            }

            Order order = Orders[_orderIndex];
            int difference = _totalAmount - order.Amount;
            if (difference != 0)
            {
                _statusText.SetText(difference < 0 ? "还差 {0} 元。" : "多了 {0} 元。", Mathf.Abs(difference));
                return;
            }

            if (_tray.Count != order.CoinCount)
            {
                _statusText.SetText("金额正确，还差 {0} 枚硬币。", order.CoinCount - _tray.Count);
                return;
            }

            _orderComplete = true;
            bool lastOrder = _orderIndex == Orders.Length - 1;
            _statusText.SetText(lastOrder ? "三笔订单都完成了！" : "找零正确！");
            _confirmLabel.SetText(lastOrder ? "再来一局" : "下一单");
            RenderTray();
        }

        private void RenderTray()
        {
            int count = _tray.Count;
            int capacity = Orders[_orderIndex].CoinCount;
            bool canAdd = !_orderComplete && count < capacity;
            for (int coin = 0; coin < CoinTypes; coin++)
            {
                _stockTexts[coin].SetText("余 {0} 枚", _stock[coin]);
                _coinButtons[coin].interactable = canAdd && _stock[coin] > 0;
            }

            for (int slot = 0; slot < TraySlots; slot++)
            {
                _slotButtons[slot].gameObject.SetActive(slot < capacity);
                bool filled = slot < count;
                _slotCoins[slot].sprite = filled ? _coinSprites[_tray[slot]] : null;
                _slotCoins[slot].enabled = filled;
                _slotButtons[slot].interactable = !_orderComplete && filled;
            }

            _totalText.SetText("托盘 {0} 元 / {1} 枚", _totalAmount, count);
        }
    }
}
