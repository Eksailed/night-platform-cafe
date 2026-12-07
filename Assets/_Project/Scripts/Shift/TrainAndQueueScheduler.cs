using System;
using System.Collections.Generic;
using NightPlatform.Data;

namespace NightPlatform.Shift
{
    public class ActiveGuestTicket
    {
        public CustomerSO Customer;
        public PatienceType Patience;
        public OrderSpec Order;
        public bool IsStoryGuest;
    }

    public class TrainAndQueueScheduler
    {
        private readonly struct ScheduledSpawn
        {
            public readonly float TriggerHour;
            public readonly ActiveGuestTicket Ticket;

            public ScheduledSpawn(float triggerHour, ActiveGuestTicket ticket)
            {
                TriggerHour = triggerHour;
                Ticket = ticket;
            }
        }

        public const int MaxWaitingQueue = 2;
        private const float OpeningGuestDelayHours = 0.08f; // ~3s at 36s/hour (~22:05)

        private readonly OrderGenerator _orderGenerator;
        private readonly Queue<ActiveGuestTicket> _waitingQueue = new Queue<ActiveGuestTicket>();
        private readonly Queue<ActiveGuestTicket> _deferredSpawns = new Queue<ActiveGuestTicket>();
        private readonly List<ScheduledSpawn> _scheduledSpawns = new List<ScheduledSpawn>();
        private readonly List<float> _trainHours = new List<float>();

        private int _nextScheduledSpawnIndex;
        private int _nextTrainIndex;

        public ShiftClock Clock { get; }
        public CustomerPatienceTracker ActivePatience { get; }
        public ActiveGuestTicket ActiveGuest { get; private set; }
        public bool HasActiveGuest => ActiveGuest != null;
        public int WaitingCount => _waitingQueue.Count;
        public bool IsNightCompleted { get; private set; }

        public event Action<int> OnTrainPassing;
        public event Action<ActiveGuestTicket> OnGuestArrivedAtCounter;
        public event Action<ActiveGuestTicket> OnGuestTimedOut;
        public event Action OnNightCompleted;

        public TrainAndQueueScheduler(OrderGenerator orderGenerator = null)
        {
            _orderGenerator = orderGenerator ?? new OrderGenerator();
            Clock = new ShiftClock();
            ActivePatience = new CustomerPatienceTracker();
            ActivePatience.OnPatienceExpired += HandleActiveGuestPatienceExpired;
        }

        public void StartNight(
            NightConfigSO config,
            IReadOnlyList<CustomerSO> genericPool,
            IIngredientAvailability availability,
            IReadOnlyList<RecipeSO> allRecipes,
            Func<CustomerSO, OrderSpec> storyOrderResolver = null,
            Func<CustomerSO, PatienceType?> storyPatienceResolver = null,
            System.Random rng = null)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            rng ??= new System.Random();

            ActiveGuest = null;
            ActivePatience.Stop();
            _waitingQueue.Clear();
            _deferredSpawns.Clear();
            _scheduledSpawns.Clear();
            _trainHours.Clear();
            _nextScheduledSpawnIndex = 0;
            _nextTrainIndex = 0;
            IsNightCompleted = false;

            Clock.StartShift(config.realSecondsPerGameHour);

            PopulateTrainSchedule(config);
            BuildGuestSchedule(
                config,
                genericPool,
                availability,
                allRecipes,
                storyOrderResolver,
                storyPatienceResolver,
                rng);
        }

        public void Tick(float deltaTime)
        {
            if (IsNightCompleted || deltaTime <= 0f)
            {
                return;
            }

            // Tick patience for the guest already at the counter before spawning any new guest this frame.
            if (ActiveGuest != null)
            {
                ActivePatience.Tick(deltaTime, Clock.IsPaused);
            }

            if (Clock.IsPaused || IsNightCompleted)
            {
                return;
            }

            Clock.Tick(deltaTime);

            ProcessDueTrains();

            if (!Clock.IsShiftTimeOver)
            {
                ProcessDueSpawns();
                DrainDeferredIntoWaitingQueue();
            }

            CheckNightCompletion();
        }

        public void CompleteCurrentGuest()
        {
            if (ActiveGuest == null)
            {
                return;
            }

            ActivePatience.Stop();
            ActiveGuest = null;
            PromoteNextGuestOrCheckCompletion();
        }

        private void PopulateTrainSchedule(NightConfigSO config)
        {
            if (config.trainArrivalHours == null || config.trainArrivalHours.Length == 0)
            {
                return;
            }

            for (int i = 0; i < config.trainArrivalHours.Length; i++)
            {
                float hour = config.trainArrivalHours[i];
                if (hour >= ShiftClock.StartHour && hour < ShiftClock.EndHour)
                {
                    _trainHours.Add(hour);
                }
            }

            _trainHours.Sort();
        }

        private void BuildGuestSchedule(
            NightConfigSO config,
            IReadOnlyList<CustomerSO> genericPool,
            IIngredientAvailability availability,
            IReadOnlyList<RecipeSO> allRecipes,
            Func<CustomerSO, OrderSpec> storyOrderResolver,
            Func<CustomerSO, PatienceType?> storyPatienceResolver,
            System.Random rng)
        {
            var storyTickets = new List<ActiveGuestTicket>();
            if (config.scheduledStoryCustomers != null)
            {
                for (int i = 0; i < config.scheduledStoryCustomers.Count; i++)
                {
                    CustomerSO storyCustomer = config.scheduledStoryCustomers[i];
                    if (storyCustomer == null)
                    {
                        continue;
                    }

                    PatienceType? resolvedPatience = storyPatienceResolver != null
                        ? storyPatienceResolver(storyCustomer)
                        : null;
                    PatienceType patience = resolvedPatience ?? storyCustomer.defaultPatienceType;

                    OrderSpec resolvedOrder = storyOrderResolver != null
                        ? storyOrderResolver(storyCustomer)
                        : null;
                    OrderSpec order = resolvedOrder ?? _orderGenerator.GenerateOrder(
                        config.weather,
                        patience,
                        availability,
                        allRecipes,
                        rng);

                    storyTickets.Add(new ActiveGuestTicket
                    {
                        Customer = storyCustomer,
                        Patience = patience,
                        Order = order,
                        IsStoryGuest = true
                    });
                }
            }

            var genericTickets = new List<ActiveGuestTicket>();
            int genericCount = Math.Max(0, config.genericGuestCount);
            if (genericCount > 0 && genericPool != null && genericPool.Count > 0)
            {
                var validGeneric = new List<CustomerSO>(genericPool.Count);
                for (int i = 0; i < genericPool.Count; i++)
                {
                    if (genericPool[i] != null)
                    {
                        validGeneric.Add(genericPool[i]);
                    }
                }

                if (validGeneric.Count > 0)
                {
                    int lastPickedIndex = -1;
                    for (int i = 0; i < genericCount; i++)
                    {
                        int pickedIndex = rng.Next(validGeneric.Count);
                        if (validGeneric.Count > 1 && pickedIndex == lastPickedIndex)
                        {
                            pickedIndex = (pickedIndex + 1) % validGeneric.Count;
                        }

                        lastPickedIndex = pickedIndex;
                        CustomerSO genericCustomer = validGeneric[pickedIndex];
                        PatienceType patience = PickGenericPatience(config.eventType, rng);
                        OrderSpec order = _orderGenerator.GenerateOrder(
                            config.weather,
                            patience,
                            availability,
                            allRecipes,
                            rng);

                        genericTickets.Add(new ActiveGuestTicket
                        {
                            Customer = genericCustomer,
                            Patience = patience,
                            Order = order,
                            IsStoryGuest = false
                        });
                    }
                }
            }

            List<ActiveGuestTicket> orderedTickets = InterleaveTickets(storyTickets, genericTickets);
            if (orderedTickets.Count == 0)
            {
                return;
            }

            float openingHour = ShiftClock.StartHour + OpeningGuestDelayHours;
            _scheduledSpawns.Add(new ScheduledSpawn(openingHour, orderedTickets[0]));

            int remaining = orderedTickets.Count - 1;
            if (remaining <= 0)
            {
                return;
            }

            if (_trainHours.Count > 0)
            {
                for (int i = 0; i < remaining; i++)
                {
                    float trainHour = _trainHours[i % _trainHours.Count];
                    _scheduledSpawns.Add(new ScheduledSpawn(trainHour, orderedTickets[i + 1]));
                }

                _scheduledSpawns.Sort((a, b) => a.TriggerHour.CompareTo(b.TriggerHour));
            }
            else
            {
                float spanStart = openingHour + 0.5f;
                float spanEnd = ShiftClock.EndHour - 0.5f;
                float step = remaining > 1 ? (spanEnd - spanStart) / (remaining - 1) : 0f;
                for (int i = 0; i < remaining; i++)
                {
                    float hour = remaining > 1 ? spanStart + step * i : (spanStart + spanEnd) * 0.5f;
                    _scheduledSpawns.Add(new ScheduledSpawn(hour, orderedTickets[i + 1]));
                }
            }
        }

        private static List<ActiveGuestTicket> InterleaveTickets(
            List<ActiveGuestTicket> storyTickets,
            List<ActiveGuestTicket> genericTickets)
        {
            var result = new List<ActiveGuestTicket>(storyTickets.Count + genericTickets.Count);
            int s = 0;
            int g = 0;

            // Start with a generic guest when available so story guests arrive on early/mid trains.
            if (g < genericTickets.Count)
            {
                result.Add(genericTickets[g++]);
            }

            while (s < storyTickets.Count || g < genericTickets.Count)
            {
                if (s < storyTickets.Count)
                {
                    result.Add(storyTickets[s++]);
                }

                if (g < genericTickets.Count)
                {
                    result.Add(genericTickets[g++]);
                }
            }

            return result;
        }

        private static PatienceType PickGenericPatience(NightEventType eventType, System.Random rng)
        {
            double roll = rng.NextDouble();
            switch (eventType)
            {
                case NightEventType.RushHour:
                    if (roll < 0.65) return PatienceType.Rushed;
                    if (roll < 0.90) return PatienceType.Standard;
                    return PatienceType.Relaxed;

                case NightEventType.DelayedExpress:
                    if (roll < 0.15) return PatienceType.Rushed;
                    if (roll < 0.50) return PatienceType.Standard;
                    return PatienceType.Relaxed;

                default:
                    if (roll < 0.35) return PatienceType.Rushed;
                    if (roll < 0.80) return PatienceType.Standard;
                    return PatienceType.Relaxed;
            }
        }

        private void ProcessDueTrains()
        {
            while (_nextTrainIndex < _trainHours.Count && Clock.CurrentHour >= _trainHours[_nextTrainIndex])
            {
                int trainIndex = _nextTrainIndex;
                _nextTrainIndex++;
                OnTrainPassing?.Invoke(trainIndex);
            }
        }

        private void ProcessDueSpawns()
        {
            while (_nextScheduledSpawnIndex < _scheduledSpawns.Count
                && Clock.CurrentHour >= _scheduledSpawns[_nextScheduledSpawnIndex].TriggerHour)
            {
                ActiveGuestTicket ticket = _scheduledSpawns[_nextScheduledSpawnIndex].Ticket;
                _nextScheduledSpawnIndex++;
                EnqueueOrActivateGuest(ticket);
            }
        }

        private void EnqueueOrActivateGuest(ActiveGuestTicket ticket)
        {
            if (ActiveGuest == null)
            {
                PromoteToCounter(ticket);
            }
            else if (_waitingQueue.Count < MaxWaitingQueue)
            {
                _waitingQueue.Enqueue(ticket);
            }
            else
            {
                _deferredSpawns.Enqueue(ticket);
            }
        }

        private void DrainDeferredIntoWaitingQueue()
        {
            while (_deferredSpawns.Count > 0 && _waitingQueue.Count < MaxWaitingQueue)
            {
                _waitingQueue.Enqueue(_deferredSpawns.Dequeue());
            }
        }

        private void PromoteToCounter(ActiveGuestTicket ticket)
        {
            ActiveGuest = ticket;
            ActivePatience.StartFor(ticket.Patience);
            OnGuestArrivedAtCounter?.Invoke(ticket);
        }

        private void HandleActiveGuestPatienceExpired()
        {
            if (ActiveGuest == null || IsNightCompleted)
            {
                return;
            }

            ActiveGuestTicket timedOut = ActiveGuest;
            ActiveGuest = null;
            OnGuestTimedOut?.Invoke(timedOut);
            PromoteNextGuestOrCheckCompletion();
        }

        private void PromoteNextGuestOrCheckCompletion()
        {
            if (_waitingQueue.Count > 0)
            {
                ActiveGuestTicket next = _waitingQueue.Dequeue();
                if (!Clock.IsShiftTimeOver)
                {
                    DrainDeferredIntoWaitingQueue();
                }

                PromoteToCounter(next);
                return;
            }

            if (!Clock.IsShiftTimeOver && _deferredSpawns.Count > 0)
            {
                ActiveGuestTicket next = _deferredSpawns.Dequeue();
                DrainDeferredIntoWaitingQueue();
                PromoteToCounter(next);
                return;
            }

            CheckNightCompletion();
        }

        private void CheckNightCompletion()
        {
            if (!IsNightCompleted && Clock.IsShiftTimeOver && ActiveGuest == null && _waitingQueue.Count == 0)
            {
                IsNightCompleted = true;
                OnNightCompleted?.Invoke();
            }
        }
    }
}
