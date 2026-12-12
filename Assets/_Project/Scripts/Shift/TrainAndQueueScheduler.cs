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
        public CustomerPatienceTracker PatienceTracker;
        public int SlotIndex = -1;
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
        public const int MaxConcurrentCounterGuests = 3;
        private const float OpeningGuestDelayHours = 0.08f; // ~3s at 36s/hour (~22:05)
        private const float WaveStaggerHours = 0.07f; // ~2.5s between passengers stepping off the same train

        private readonly OrderGenerator _orderGenerator;
        private readonly Queue<ActiveGuestTicket> _waitingQueue = new Queue<ActiveGuestTicket>();
        private readonly Queue<ActiveGuestTicket> _deferredSpawns = new Queue<ActiveGuestTicket>();
        private readonly List<ScheduledSpawn> _scheduledSpawns = new List<ScheduledSpawn>();
        private readonly List<float> _trainHours = new List<float>();
        private readonly ActiveGuestTicket[] _counterSlots = new ActiveGuestTicket[MaxConcurrentCounterGuests];
        private readonly CustomerPatienceTracker[] _slotPatienceTrackers = new CustomerPatienceTracker[MaxConcurrentCounterGuests];

        private int _counterCapacity = 1;
        private float _patienceMultiplier = 1f;
        private int _nextScheduledSpawnIndex;
        private int _nextTrainIndex;

        public ShiftClock Clock { get; }
        public CustomerPatienceTracker ActivePatience { get; }
        public int CounterCapacity => _counterCapacity;
        public float PatienceMultiplier => _patienceMultiplier;
        public ActiveGuestTicket ActiveGuest => GetFirstOccupiedGuest();
        public bool HasActiveGuest => ActiveCounterGuestCount > 0;
        public IReadOnlyList<ActiveGuestTicket> CounterSlots => _counterSlots;
        public int WaitingCount => _waitingQueue.Count;
        public bool IsNightCompleted { get; private set; }

        public int ActiveCounterGuestCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _counterCapacity; i++)
                {
                    if (_counterSlots[i] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public event Action<int> OnTrainPassing;
        public event Action<ActiveGuestTicket> OnGuestArrivedAtCounter;
        public event Action<int, ActiveGuestTicket> OnGuestArrivedAtSlot;
        public event Action<ActiveGuestTicket> OnGuestTimedOut;
        public event Action<int, ActiveGuestTicket> OnGuestTimedOutAtSlot;
        public event Action OnNightCompleted;

        public TrainAndQueueScheduler(OrderGenerator orderGenerator = null)
        {
            _orderGenerator = orderGenerator ?? new OrderGenerator();
            Clock = new ShiftClock();

            ActivePatience = new CustomerPatienceTracker();
            _slotPatienceTrackers[0] = ActivePatience;
            for (int i = 1; i < MaxConcurrentCounterGuests; i++)
            {
                _slotPatienceTrackers[i] = new CustomerPatienceTracker();
            }

            for (int i = 0; i < MaxConcurrentCounterGuests; i++)
            {
                int capturedSlot = i;
                _slotPatienceTrackers[i].OnPatienceExpired += () => HandleSlotPatienceExpired(capturedSlot);
            }
        }

        public void StartNight(
            NightConfigSO config,
            IReadOnlyList<CustomerSO> genericPool,
            IIngredientAvailability availability,
            IReadOnlyList<RecipeSO> allRecipes,
            Func<CustomerSO, OrderSpec> storyOrderResolver = null,
            Func<CustomerSO, PatienceType?> storyPatienceResolver = null,
            System.Random rng = null,
            int maxConcurrentCounterGuests = 1,
            float patienceMultiplier = 1f)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            rng ??= new System.Random();

            _counterCapacity = Math.Max(1, Math.Min(MaxConcurrentCounterGuests, maxConcurrentCounterGuests));
            _patienceMultiplier = patienceMultiplier > 0f ? patienceMultiplier : 1f;

            for (int i = 0; i < MaxConcurrentCounterGuests; i++)
            {
                _counterSlots[i] = null;
                _slotPatienceTrackers[i].Stop();
            }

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

        public void SetPatienceMultiplier(float patienceMultiplier)
        {
            _patienceMultiplier = patienceMultiplier > 0f ? patienceMultiplier : 1f;
        }

        public ActiveGuestTicket GetSlotGuest(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _counterCapacity)
            {
                return null;
            }

            return _counterSlots[slotIndex];
        }

        public CustomerPatienceTracker GetSlotPatience(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _counterCapacity)
            {
                return null;
            }

            return _slotPatienceTrackers[slotIndex];
        }

        public void Tick(float deltaTime, float patienceDrainScale = 1f)
        {
            if (IsNightCompleted || deltaTime <= 0f)
            {
                return;
            }

            float patienceDt = deltaTime * (patienceDrainScale < 0.1f ? 0.1f : patienceDrainScale);

            // Tick patience independently for all guests already at the counter before spawning any new guest this frame.
            for (int i = 0; i < _counterCapacity; i++)
            {
                if (_counterSlots[i] != null)
                {
                    _slotPatienceTrackers[i].Tick(patienceDt, Clock.IsPaused);
                }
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

            FillOpenCounterSlots();
            CheckNightCompletion();
        }

        public void CompleteCurrentGuest()
        {
            int slotIndex = FindFirstOccupiedSlotIndex();
            if (slotIndex < 0)
            {
                return;
            }

            CompleteGuestInSlot(slotIndex);
        }

        public void CompleteGuestInSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _counterCapacity || _counterSlots[slotIndex] == null)
            {
                return;
            }

            _slotPatienceTrackers[slotIndex].Stop();
            _counterSlots[slotIndex].SlotIndex = -1;
            _counterSlots[slotIndex] = null;

            if (!Clock.IsPaused)
            {
                PromoteNextIntoSlotOrCheckCompletion(slotIndex);
            }
            else
            {
                CheckNightCompletion();
            }
        }

        public bool TryDequeueNextGuest(out ActiveGuestTicket ticket)
        {
            if (_waitingQueue.Count > 0)
            {
                ticket = _waitingQueue.Dequeue();
                if (!Clock.IsShiftTimeOver)
                {
                    DrainDeferredIntoWaitingQueue();
                }

                return true;
            }

            if (!Clock.IsShiftTimeOver && _deferredSpawns.Count > 0)
            {
                ticket = _deferredSpawns.Dequeue();
                DrainDeferredIntoWaitingQueue();
                return true;
            }

            ticket = null;
            return false;
        }

        public bool TryPromoteNextToSlot(out ActiveGuestTicket ticket, float patienceMultiplier = -1f)
        {
            int openSlot = FindFirstOpenSlotIndex();
            if (openSlot < 0)
            {
                ticket = null;
                return false;
            }

            if (!TryDequeueNextGuest(out ticket))
            {
                return false;
            }

            float effectiveMultiplier = patienceMultiplier > 0f ? patienceMultiplier : _patienceMultiplier;
            PromoteToSlot(openSlot, ticket, effectiveMultiplier);
            return true;
        }

        public void FillOpenCounterSlots()
        {
            while (!Clock.IsPaused && !IsNightCompleted)
            {
                if (!TryPromoteNextToSlot(out _, _patienceMultiplier))
                {
                    break;
                }
            }

            CheckNightCompletion();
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
                        rng,
                        storyCustomer);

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
                            rng,
                            genericCustomer,
                            config.nightNumber);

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

            if (_counterCapacity > 1)
            {
                ScheduleMultiGuestWaves(orderedTickets, openingHour, remaining);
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

        private void ScheduleMultiGuestWaves(List<ActiveGuestTicket> orderedTickets, float openingHour, int remaining)
        {
            float maxSpawnHour = ShiftClock.EndHour - 0.15f;

            if (_trainHours.Count > 0)
            {
                // Group passengers into natural 2-3 guest train waves so the player regularly sees
                // multiple simultaneous visitors from Night 1 onward while finishing cleanly before 05:00.
                int waveCount = Math.Min(_trainHours.Count, Math.Max(1, (remaining + 1) / 2));
                var waveHours = new float[waveCount];
                for (int w = 0; w < waveCount; w++)
                {
                    int trainIndex = waveCount == 1
                        ? 0
                        : (w * (_trainHours.Count - 1)) / (waveCount - 1);
                    waveHours[w] = _trainHours[trainIndex];
                }

                var countPerWave = new int[waveCount];
                for (int i = 0; i < remaining; i++)
                {
                    int waveIndex = i % waveCount;
                    int indexInWave = countPerWave[waveIndex]++;
                    float triggerHour = Math.Min(waveHours[waveIndex] + indexInWave * WaveStaggerHours, maxSpawnHour);
                    _scheduledSpawns.Add(new ScheduledSpawn(triggerHour, orderedTickets[i + 1]));
                }

                _scheduledSpawns.Sort((a, b) => a.TriggerHour.CompareTo(b.TriggerHour));
            }
            else
            {
                float spanStart = openingHour + 0.35f;
                float spanEnd = ShiftClock.EndHour - 0.5f;
                int waveCount = Math.Max(1, (remaining + 1) / 2);
                float step = waveCount > 1 ? (spanEnd - spanStart) / (waveCount - 1) : 0f;
                var countPerWave = new int[waveCount];

                for (int i = 0; i < remaining; i++)
                {
                    int waveIndex = i % waveCount;
                    int indexInWave = countPerWave[waveIndex]++;
                    float baseHour = waveCount > 1 ? spanStart + step * waveIndex : (spanStart + spanEnd) * 0.5f;
                    float triggerHour = Math.Min(baseHour + indexInWave * WaveStaggerHours, maxSpawnHour);
                    _scheduledSpawns.Add(new ScheduledSpawn(triggerHour, orderedTickets[i + 1]));
                }

                _scheduledSpawns.Sort((a, b) => a.TriggerHour.CompareTo(b.TriggerHour));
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
            int openSlot = FindFirstOpenSlotIndex();
            if (openSlot >= 0 && !Clock.IsPaused)
            {
                PromoteToSlot(openSlot, ticket, _patienceMultiplier);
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

        private void PromoteToSlot(int slotIndex, ActiveGuestTicket ticket, float patienceMultiplier)
        {
            ticket.SlotIndex = slotIndex;
            ticket.PatienceTracker = _slotPatienceTrackers[slotIndex];
            _counterSlots[slotIndex] = ticket;

            float effectiveMultiplier = patienceMultiplier;
            if (ticket.Order != null && ticket.Order.IsGroupOrder)
            {
                effectiveMultiplier *= ticket.Order.TotalItemCount >= 3 ? 1.85f : 1.45f;
            }

            _slotPatienceTrackers[slotIndex].StartForWithMultiplier(ticket.Patience, effectiveMultiplier);
            OnGuestArrivedAtSlot?.Invoke(slotIndex, ticket);
            OnGuestArrivedAtCounter?.Invoke(ticket);
        }

        private void HandleSlotPatienceExpired(int slotIndex)
        {
            ActiveGuestTicket timedOut = _counterSlots[slotIndex];
            if (timedOut == null || IsNightCompleted)
            {
                return;
            }

            _counterSlots[slotIndex] = null;
            timedOut.SlotIndex = -1;
            OnGuestTimedOutAtSlot?.Invoke(slotIndex, timedOut);
            OnGuestTimedOut?.Invoke(timedOut);

            if (!Clock.IsPaused)
            {
                PromoteNextIntoSlotOrCheckCompletion(slotIndex);
            }
            else
            {
                CheckNightCompletion();
            }
        }

        private void PromoteNextIntoSlotOrCheckCompletion(int preferredSlotIndex)
        {
            if (preferredSlotIndex >= 0
                && preferredSlotIndex < _counterCapacity
                && _counterSlots[preferredSlotIndex] == null
                && TryDequeueNextGuest(out ActiveGuestTicket next))
            {
                PromoteToSlot(preferredSlotIndex, next, _patienceMultiplier);
                return;
            }

            CheckNightCompletion();
        }

        private int FindFirstOpenSlotIndex()
        {
            for (int i = 0; i < _counterCapacity; i++)
            {
                if (_counterSlots[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindFirstOccupiedSlotIndex()
        {
            for (int i = 0; i < _counterCapacity; i++)
            {
                if (_counterSlots[i] != null)
                {
                    return i;
                }
            }

            return -1;
        }

        private ActiveGuestTicket GetFirstOccupiedGuest()
        {
            int index = FindFirstOccupiedSlotIndex();
            return index >= 0 ? _counterSlots[index] : null;
        }

        private void CheckNightCompletion()
        {
            if (!IsNightCompleted && Clock.IsShiftTimeOver && ActiveCounterGuestCount == 0 && _waitingQueue.Count == 0)
            {
                IsNightCompleted = true;
                OnNightCompleted?.Invoke();
            }
        }
    }
}
