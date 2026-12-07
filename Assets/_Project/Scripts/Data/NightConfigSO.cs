using System.Collections.Generic;
using UnityEngine;

namespace NightPlatform.Data
{
    [CreateAssetMenu(menuName = "NightPlatform/NightConfig", fileName = "Night_")]
    public class NightConfigSO : ScriptableObject
    {
        public int nightNumber = 1;
        public string nightTitle;
        public WeatherType weather = WeatherType.Rain;
        public NightEventType eventType = NightEventType.None;
        [TextArea(2, 3)] public string forecastNote;
        public float[] trainArrivalHours = { 22.7f, 24.2f, 25.8f, 27.3f }; // 22:42, 00:12, 01:48, 03:18
        public List<CustomerSO> scheduledStoryCustomers = new List<CustomerSO>();
        public int genericGuestCount = 3;
        public float realSecondsPerGameHour = 36f; // ~4.2 min for 7 hours (22:00..05:00)
    }
}
