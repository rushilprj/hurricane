using System;
using UnityEngine;

namespace Hurricane.World
{
    /// <summary>
    /// Categories of crimes raised by world and vehicle systems.
    /// </summary>
    public enum CrimeType
    {
        Generic = 0,
        CarTheft = 1,
        RedLightViolation = 2,
        RecklessDriving = 3,
        BorderEvasion = 4,
        Assault = 5
    }

    /// <summary>
    /// Payload describing a crime committed in the world.
    /// </summary>
    [Serializable]
    public struct CrimeEventData
    {
        public CrimeType crimeType;
        public Vector3 location;
        public CityId city;
        public GameObject offender;
        public GameObject victim;
        public int suggestedWantedStars;
        public string description;

        public CrimeEventData(
            CrimeType crimeType,
            Vector3 location,
            CityId city,
            GameObject offender = null,
            GameObject victim = null,
            int suggestedWantedStars = 1,
            string description = "")
        {
            this.crimeType = crimeType;
            this.location = location;
            this.city = city;
            this.offender = offender;
            this.victim = victim;
            this.suggestedWantedStars = Mathf.Max(1, suggestedWantedStars);
            this.description = description;
        }
    }

    /// <summary>
    /// Lightweight static event bus for world-level crime and border events so Police/Wanted systems
    /// can subscribe in one place without tight coupling to individual world objects.
    /// </summary>
    public static class WorldCrimeEvents
    {
        /// <summary>
        /// Fired whenever a vehicle theft, red-light violation, or border evasion occurs.
        /// </summary>
        public static event Action<CrimeEventData> OnCrimeCommitted;

        public static void RaiseCrimeCommitted(CrimeEventData data)
        {
            OnCrimeCommitted?.Invoke(data);
        }
    }
}
