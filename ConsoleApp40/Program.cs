using System;
using System.Collections.Generic;
using System.Linq;

namespace RPGStatsEngine
{
    public class Effect
    {
        public string Name { get; set; }
        public int ModifierValue { get; set; }
        public int Duration { get; set; }
        public LinkedListNode<Effect> Node { get; set; }

        public Effect(string name, int modifierValue, int duration)
        {
            Name = name;
            ModifierValue = modifierValue;
            Duration = duration;
        }
    }

    public class Modifier
    {
        public int Value { get; set; }
        public string Source { get; set; }

        public Modifier(int value, string source)
        {
            Value = value;
            Source = source;
        }
    }

    public class Stat
    {
        private int _baseValue;
        private LinkedList<Effect> _activeEffects;

        public string Name { get; set; }
        public int MaxValue { get; set; }
        public event Action<Stat> OnStatChanged;
        public event Action<int, double> OnStatThresholdReached;

        public Stat(string name, int baseValue, int maxValue)
        {
            Name = name;
            _baseValue = baseValue;
            MaxValue = maxValue;
            _activeEffects = new LinkedList<Effect>();
        }

        public int CurrentValue
        {
            get
            {
                int totalModifier = 0;
                var node = _activeEffects.First;
                while (node != null)
                {
                    totalModifier += node.Value.ModifierValue;
                    node = node.Next;
                }
                int value = _baseValue + totalModifier;
                if (value > MaxValue) value = MaxValue;
                if (value < 0) value = 0;
                return value;
            }
        }

        public void AddEffect(Effect effect)
        {
            effect.Node = _activeEffects.AddLast(effect);
            OnStatChanged?.Invoke(this);
            CheckThreshold();
        }

        public void RemoveEffect(Effect effect)
        {
            if (effect.Node != null && _activeEffects.Contains(effect.Node.Value))
            {
                _activeEffects.Remove(effect.Node);
                OnStatChanged?.Invoke(this);
                CheckThreshold();
            }
        }

        private void CheckThreshold()
        {
            int current = CurrentValue;
            double percent = (double)current / MaxValue * 100;
            if (percent < 10)
                OnStatThresholdReached?.Invoke(current, percent);
        }

        public static Stat operator +(Stat stat, Modifier modifier)
        {
            stat._baseValue += modifier.Value;
            stat.OnStatChanged?.Invoke(stat);
            stat.CheckThreshold();
            return stat;
        }

        public static Stat operator -(Stat stat, Modifier modifier)
        {
            stat._baseValue -= modifier.Value;
            if (stat._baseValue < 0) stat._baseValue = 0;
            stat.OnStatChanged?.Invoke(stat);
            stat.CheckThreshold();
            return stat;
        }

        public static implicit operator int(Stat stat)
        {
            return stat.CurrentValue;
        }

        public static explicit operator Stat(int value)
        {
            return new Stat("Imported", value, value * 2);
        }

        public void UpdateEffects()
        {
            var toRemove = new List<Effect>();
            var node = _activeEffects.First;
            while (node != null)
            {
                node.Value.Duration--;
                if (node.Value.Duration <= 0)
                    toRemove.Add(node.Value);
                node = node.Next;
            }

            foreach (var effect in toRemove)
                RemoveEffect(effect);
        }
    }
}

namespace TradingBotCore
{
    public class Price : IComparable<Price>
    {
        public decimal Value { get; set; }

        public Price(decimal value)
        {
            Value = value;
        }

        public static bool operator >(Price p1, Price p2)
        {
            return p1.Value > p2.Value;
        }

        public static bool operator <(Price p1, Price p2)
        {
            return p1.Value < p2.Value;
        }

        public static bool operator >=(Price p1, Price p2)
        {
            return p1.Value >= p2.Value;
        }

        public static bool operator <=(Price p1, Price p2)
        {
            return p1.Value <= p2.Value;
        }

        public static decimal operator %(Price price, decimal percent)
        {
            return price.Value * percent / 100;
        }

        public int CompareTo(Price other)
        {
            return this.Value.CompareTo(other.Value);
        }

        public override string ToString()
        {
            return $"{Value:F2}";
        }
    }

    public class Order
    {
        public string Id { get; set; }
        public Price OrderPrice { get; set; }
        public int Quantity { get; set; }
        public bool IsBuy { get; set; }

        public Order(string id, Price price, int quantity, bool isBuy)
        {
            Id = id;
            OrderPrice = price;
            Quantity = quantity;
            IsBuy = isBuy;
        }
    }

    public class Trade
    {
        public Order BuyOrder { get; set; }
        public Order SellOrder { get; set; }
        public Price TradePrice { get; set; }
        public int Quantity { get; set; }
        public decimal Commission { get; set; }

        public Trade(Order buy, Order sell, Price price, int quantity, decimal commissionPercent)
        {
            BuyOrder = buy;
            SellOrder = sell;
            TradePrice = price;
            Quantity = quantity;
            Commission = price % commissionPercent;
        }
    }

    public delegate bool TriggerCondition(Price currentPrice);

    public class TradingTerminal
    {
        public SortedSet<Order> BuyOrders { get; private set; }
        public SortedSet<Order> SellOrders { get; private set; }
        public event Action<Trade> TradeExecuted;

        public TradingTerminal()
        {
            BuyOrders = new SortedSet<Order>(new OrderComparer(false));
            SellOrders = new SortedSet<Order>(new OrderComparer(true));
        }

        public void AddOrder(Order order)
        {
            if (order.IsBuy)
                BuyOrders.Add(order);
            else
                SellOrders.Add(order);

            MatchOrders();
        }

        private void MatchOrders()
        {
            bool matched = true;
            while (matched && BuyOrders.Count > 0 && SellOrders.Count > 0)
            {
                matched = false;
                Order bestBuy = BuyOrders.Max;
                Order bestSell = SellOrders.Min;

                if (bestBuy.OrderPrice >= bestSell.OrderPrice)
                {
                    int quantity = Math.Min(bestBuy.Quantity, bestSell.Quantity);
                    var trade = new Trade(bestBuy, bestSell, bestSell.OrderPrice, quantity, 0.5m);
                    TradeExecuted?.Invoke(trade);

                    bestBuy.Quantity -= quantity;
                    bestSell.Quantity -= quantity;

                    if (bestBuy.Quantity == 0)
                        BuyOrders.Remove(bestBuy);
                    if (bestSell.Quantity == 0)
                        SellOrders.Remove(bestSell);

                    matched = true;
                }
            }
        }

        public void ProcessTriggers(Price currentPrice, List<TriggerCondition> triggers)
        {
            foreach (var trigger in triggers)
            {
                if (trigger(currentPrice))
                {
                    Console.WriteLine($"[ТРИГГЕР] Условие выполнено при цене {currentPrice}");
                }
            }
        }
    }

    public class OrderComparer : IComparer<Order>
    {
        private bool _sellOrder;

        public OrderComparer(bool sellOrder)
        {
            _sellOrder = sellOrder;
        }

        public int Compare(Order x, Order y)
        {
            int priceCompare;
            if (_sellOrder)
                priceCompare = x.OrderPrice.CompareTo(y.OrderPrice);
            else
                priceCompare = y.OrderPrice.CompareTo(x.OrderPrice);

            if (priceCompare != 0)
                return priceCompare;
            return x.Id.CompareTo(y.Id);
        }
    }

    public class Portfolio
    {
        public Dictionary<string, int> Assets { get; private set; }
        public decimal Balance { get; private set; }

        public Portfolio(decimal initialBalance)
        {
            Assets = new Dictionary<string, int>();
            Balance = initialBalance;
        }

        public void UpdateFromTrade(Trade trade)
        {
            decimal totalCost = trade.TradePrice.Value * trade.Quantity;
            Balance -= totalCost + trade.Commission;

            string assetName = "STOCK";
            if (!Assets.ContainsKey(assetName))
                Assets[assetName] = 0;
            Assets[assetName] += trade.Quantity;

            Console.WriteLine($"[ПОРТФЕЛЬ] Обновлен. Баланс: {Balance:F2}, Активов: {Assets[assetName]}");
        }
    }
}

namespace NotificationDispatcher
{
    public enum UserLevel
    {
        Guest,
        User,
        Admin
    }

    public interface IUser
    {
        string Name { get; set; }
        UserLevel Level { get; set; }
        DeliveryMethod PreferredMethod { get; set; }
        void Receive(string message);
    }

    public class User : IUser
    {
        public string Name { get; set; }
        public UserLevel Level { get; set; }
        public DeliveryMethod PreferredMethod { get; set; }

        public User(string name, UserLevel level, DeliveryMethod method)
        {
            Name = name;
            Level = level;
            PreferredMethod = method;
        }

        public void Receive(string message)
        {
            Console.WriteLine($"  Доставлено {PreferredMethod} пользователю {Name} (Уровень: {Level}): {message}");
        }
    }

    public delegate void DeliveryMethod(string message, string recipient);

    public class PriorityLevel
    {
        public int Level { get; private set; }

        public PriorityLevel(int level)
        {
            Level = level;
        }

        public static PriorityLevel operator ++(PriorityLevel p)
        {
            p.Level = Math.Min(p.Level + 1, 10);
            return p;
        }

        public static PriorityLevel operator --(PriorityLevel p)
        {
            p.Level = Math.Max(p.Level - 1, 0);
            return p;
        }

        public override string ToString()
        {
            return Level.ToString();
        }
    }

    public class NotificationDispatcher
    {
        private Lookup<UserLevel, IUser> _userLookup;
        private Queue<Notification> _queue;
        private int _pendingDeliveries;
        public event Action OnAllDeliveriesCompleted;

        public NotificationDispatcher(List<IUser> users)
        {
            _userLookup = (Lookup<UserLevel, IUser>)users.ToLookup(u => u.Level);
            _queue = new Queue<Notification>();
            _pendingDeliveries = 0;
        }

        public void SendNotification(string message, UserLevel targetLevel, PriorityLevel priority)
        {
            var users = _userLookup[targetLevel].ToList();
            if (users.Count == 0)
            {
                Console.WriteLine($"Нет пользователей с уровнем {targetLevel}");
                return;
            }

            var notification = new Notification
            {
                Message = message,
                TargetUsers = users,
                Priority = priority
            };

            _queue.Enqueue(notification);
            ProcessQueue();
        }

        private void ProcessQueue()
        {
            while (_queue.Count > 0 && _pendingDeliveries == 0)
            {
                var notification = _queue.Dequeue();
                _pendingDeliveries = notification.TargetUsers.Count;

                Console.WriteLine($"\nОтправка уведомления с приоритетом {notification.Priority}: {notification.Message}");

                foreach (var user in notification.TargetUsers)
                {
                    user.PreferredMethod(notification.Message, user.Name);
                    DeliveryCompleted();
                }
            }
        }

        private void DeliveryCompleted()
        {
            _pendingDeliveries--;
            if (_pendingDeliveries == 0)
            {
                Console.WriteLine("Все уведомления доставлены");
                OnAllDeliveriesCompleted?.Invoke();
            }
        }
    }

    public class Notification
    {
        public string Message { get; set; }
        public List<IUser> TargetUsers { get; set; }
        public PriorityLevel Priority { get; set; }
    }

    public static class DeliveryMethods
    {
        public static void SendEmail(string message, string recipient)
        {
            Console.WriteLine($"    [EMAIL] {recipient}: {message}");
        }

        public static void SendSMS(string message, string recipient)
        {
            Console.WriteLine($"    [SMS] {recipient}: {message}");
        }

        public static void SendPush(string message, string recipient)
        {
            Console.WriteLine($"    [PUSH] {recipient}: {message}");
        }
    }
}

class Program
{
    static void Main()
    {
        Console.WriteLine("=".Repeat(60));
        Console.WriteLine("СИСТЕМА 08: Динамические Характеристики");
        Console.WriteLine("=".Repeat(60));

        var stamina = new RPGStatsEngine.Stat("Выносливость", 100, 100);
        stamina.OnStatChanged += (s) => Console.WriteLine($"  Стат изменен: {s.Name} = {s.CurrentValue}");
        stamina.OnStatThresholdReached += (value, percent) => Console.WriteLine($"  [СОБЫТИЕ] Порог достигнут! Значение: {value}, Процент: {percent:F1}%");

        Console.WriteLine($"\nТекущая выносливость: {stamina.CurrentValue}");

        var effect = new RPGStatsEngine.Effect("Усталость", -15, 3);
        stamina.AddEffect(effect);
        Console.WriteLine($"После баффа: {stamina.CurrentValue}");

        var modifier = new RPGStatsEngine.Modifier(-10, "Травма");
        stamina = stamina + modifier;
        Console.WriteLine($"После модификатора: {stamina.CurrentValue}");

        stamina.UpdateEffects();
        Console.WriteLine($"После обновления эффектов: {stamina.CurrentValue}");

        stamina.UpdateEffects();
        stamina.UpdateEffects();

        Console.WriteLine($"\n\n" + "=".Repeat(60));
        Console.WriteLine("СИСТЕМА 09: Торговый Терминал с Авто-ордерами");
        Console.WriteLine("=".Repeat(60));

        var terminal = new TradingBotCore.TradingTerminal();
        var portfolio = new TradingBotCore.Portfolio(10000);

        terminal.TradeExecuted += (trade) =>
        {
            Console.WriteLine($"\n[СОБЫТИЕ] Сделка исполнена!");
            Console.WriteLine($"  Цена: {trade.TradePrice}, Кол-во: {trade.Quantity}");
            Console.WriteLine($"  Комиссия: {trade.Commission:F2}");
            portfolio.UpdateFromTrade(trade);
        };

        var buyOrder1 = new TradingBotCore.Order("B1", new TradingBotCore.Price(150), 10, true);
        var buyOrder2 = new TradingBotCore.Order("B2", new TradingBotCore.Price(155), 5, true);
        var sellOrder1 = new TradingBotCore.Order("S1", new TradingBotCore.Price(148), 8, false);
        var sellOrder2 = new TradingBotCore.Order("S2", new TradingBotCore.Price(152), 7, false);

        Console.WriteLine("\nДобавление ордеров:");
        terminal.AddOrder(buyOrder1);
        terminal.AddOrder(buyOrder2);
        terminal.AddOrder(sellOrder1);
        terminal.AddOrder(sellOrder2);

        var currentPrice = new TradingBotCore.Price(153);
        var triggers = new List<TradingBotCore.TriggerCondition>
        {
            (price) => price.Value > 150,
            (price) => price.Value > 160
        };

        terminal.ProcessTriggers(currentPrice, triggers);

        Console.WriteLine($"\nСтакан: {terminal.BuyOrders.Count} ордеров на покупку, {terminal.SellOrders.Count} ордеров на продажу");

        Console.WriteLine("\n\n" + "=".Repeat(60));
        Console.WriteLine("СИСТЕМА 10: Движок Умных Уведомлений");
        Console.WriteLine("=".Repeat(60));

        var users = new System.Collections.Generic.List<NotificationDispatcher.IUser>
        {
            new NotificationDispatcher.User("Иван", NotificationDispatcher.UserLevel.Admin, NotificationDispatcher.DeliveryMethods.SendEmail),
            new NotificationDispatcher.User("Мария", NotificationDispatcher.UserLevel.User, NotificationDispatcher.DeliveryMethods.SendSMS),
            new NotificationDispatcher.User("Петр", NotificationDispatcher.UserLevel.User, NotificationDispatcher.DeliveryMethods.SendPush),
            new NotificationDispatcher.User("Анна", NotificationDispatcher.UserLevel.Guest, NotificationDispatcher.DeliveryMethods.SendEmail),
            new NotificationDispatcher.User("Сергей", NotificationDispatcher.UserLevel.Admin, NotificationDispatcher.DeliveryMethods.SendSMS)
        };

        var dispatcher = new NotificationDispatcher.NotificationDispatcher(users);
        dispatcher.OnAllDeliveriesCompleted += () => Console.WriteLine("\n[СОБЫТИЕ] Все доставки завершены!");

        var priority = new NotificationDispatcher.PriorityLevel(5);
        Console.WriteLine($"\nНачальный приоритет: {priority}");
        priority++;
        Console.WriteLine($"После ++ : {priority}");
        priority--;
        Console.WriteLine($"После -- : {priority}");

        Console.WriteLine("\nОтправка уведомления администраторам:");
        dispatcher.SendNotification("Критическая ошибка сервера", NotificationDispatcher.UserLevel.Admin, priority);

        Console.WriteLine("\nОтправка уведомления обычным пользователям:");
        priority++;
        dispatcher.SendNotification("Новое обновление доступно", NotificationDispatcher.UserLevel.User, priority);

        Console.WriteLine("\nОтправка уведомления гостям:");
        dispatcher.SendNotification("Добро пожаловать на сайт", NotificationDispatcher.UserLevel.Guest, priority);

        Console.WriteLine("\n\nВсе системы успешно протестированы!");
    }
}

public static class StringExtensions
{
    public static string Repeat(this string str, int count)
    {
        return new string(str[0], count);
    }
}