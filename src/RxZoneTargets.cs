//  Prescribed burn targets by zone, for Social Climate Fire with Density Succession.

using Landis.SpatialModeling;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Landis.Extension.SocialClimateFire
{
    /// <summary>One row of the RxZoneTargets or RxHarvestTargets table.</summary>
    public class RxZoneTarget
    {
        public string Name;
        /// <summary>Fraction of the zone's active sites to burn per year, or of the harvested sites to burn once.</summary>
        public double Fraction;
        /// <summary>Harvest targets: years over which the burning after a harvest is spread.  Otherwise 0.</summary>
        public int Years;
        /// <summary>Size of one burn (ha).</summary>
        public double BurnSize;
        /// <summary>Map codes in the RxZonesMap, or in the harvest prescription maps, that make up the zone.</summary>
        public List<int> MapCodes = new List<int>();
    }

    /// <summary>
    /// Keeps the prescribed burn account of every zone.  Each year a zone's balance grows by its
    /// target (sites) and each burn takes off the sites it burned.  A burn can start while the
    /// balance is at least half a burn, so that burns have the size asked for and the balance
    /// stays around zero.  Area that could not be burned (weather, daily limit) stays in the
    /// balance for the next years.
    ///
    /// Harvest targets use the prescription maps that a harvest extension writes during the run as
    /// a second zone layer.  Each new map replaces the one before.  A harvested site belongs to its
    /// harvest zone, instead of any zone of the RxZonesMap, until a prescribed fire burns it or
    /// the next map comes.
    /// </summary>
    public class RxZoneProgram
    {
        private class Zone
        {
            public RxZoneTarget Target;
            public List<ActiveSite> Sites = new List<ActiveSite>();
            public int BurnSites;
            public double AnnualSites;
            public double Balance;
            public double CarriedIn;
            public double Dropped;
            public int YearsLeft;     // harvest targets: years in which the target is still added
            public int HarvestSites;  // harvest targets: sites in the latest map
            public double Added;      // this year's target
            public int SitesBurned;
            public int Fires;
            public List<ActiveSite> Ignitions;  // this year's possible burn starts, in random order
            public int NextIgnition;
        }

        private readonly List<Zone> zones = new List<Zone>();
        private readonly ISiteVar<int> mapZones;  // zone from the RxZonesMap, for sites that leave a harvest zone
        private readonly string harvestMaps;
        private readonly Dictionary<int, int> zoneOfPrescription = new Dictionary<int, int>();
        private int lastHarvestMap = -1;     // year of the latest map read
        private int lastYearChecked = 0;

        //---------------------------------------------------------------------

        /// <summary>
        /// Replaces the map codes in SiteVars.RxZones by the number of the zone they belong to (0 =
        /// no target), so that a burn can spread over all of its zone's map codes and no further.
        /// </summary>
        public RxZoneProgram(List<RxZoneTarget> targets, List<RxZoneTarget> harvestTargets, string harvestMaps)
        {
            this.harvestMaps = harvestMaps;
            Dictionary<int, int> zoneOfCode = new Dictionary<int, int>();
            foreach (RxZoneTarget target in targets)
                AddZone(target, zoneOfCode);
            foreach (RxZoneTarget target in harvestTargets)
                AddZone(target, zoneOfPrescription);

            mapZones = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
            {
                int number;
                zoneOfCode.TryGetValue(SiteVars.RxZones[site], out number);
                SiteVars.RxZones[site] = number;
                mapZones[site] = number;
                if (number > 0)
                    zones[number - 1].Sites.Add(site);
            }

            foreach (Zone zone in zones.Where(z => z.Target.Years == 0))
            {
                zone.AnnualSites = zone.Target.Fraction * zone.Sites.Count;
                if (zone.Sites.Count == 0)
                    PlugIn.ModelCore.UI.WriteLine("   NOTE: Prescribed burn zone {0} has no active sites.", zone.Target.Name);
            }
            PlugIn.ModelCore.UI.WriteLine("   Prescribed burn targets: {0} zones, {1:0.0} sites per year.  NumberRxAnnualFires and TargetRxSize are not used.",
                targets.Count, zones.Sum(z => z.AnnualSites));
            if (harvestTargets.Count > 0)
                PlugIn.ModelCore.UI.WriteLine("   Prescribed burn targets after harvest: {0} zones, from the prescription maps {1}", harvestTargets.Count, harvestMaps);
        }

        private void AddZone(RxZoneTarget target, Dictionary<int, int> zoneOfCode)
        {
            Zone zone = new Zone();
            zone.Target = target;
            zone.BurnSites = Math.Max(1, (int)Math.Round(target.BurnSize / PlugIn.ModelCore.CellArea));
            zones.Add(zone);
            foreach (int code in target.MapCodes)
                zoneOfCode[code] = zones.Count;
        }

        //---------------------------------------------------------------------

        public void StartYear(int currentTime)
        {
            foreach (Zone zone in zones)
            {
                zone.CarriedIn = zone.Balance;
                zone.Dropped = 0.0;
            }

            if (harvestMaps != null)
                ReadNewHarvestMap(currentTime);

            foreach (Zone zone in zones)
            {
                zone.Added = zone.AnnualSites;
                if (zone.Target.Years > 0 && zone.YearsLeft-- <= 0)
                {
                    zone.YearsLeft = 0;
                    zone.Added = 0.0;
                }
                zone.Balance += zone.Added;
                zone.SitesBurned = 0;
                zone.Fires = 0;
                zone.NextIgnition = 0;
                zone.Ignitions = null;
                if (CanBurn(zone))
                    zone.Ignitions = ShuffleByWeight(zone.Sites, zones.IndexOf(zone) + 1);
            }
        }

        //---------------------------------------------------------------------

        /// <summary>
        /// Reads the latest prescription map written since the last check.  When fire runs before
        /// harvest in a year, that year's map is found a year later.
        /// </summary>
        private void ReadNewHarvestMap(int currentTime)
        {
            //  With a harvest extension in the scenario, a map older than the run was left by an earlier run.
            bool harvestInRun = PlugIn.ModelCore.GetSiteVar<int>("Harvest.TimeOfLastEvent") != null;
            string path = null;
            for (int year = currentTime; year >= lastYearChecked && year > lastHarvestMap; year--)
            {
                string name = MapNames.ReplaceTemplateVars(harvestMaps, year);
                if (!File.Exists(name))
                    continue;
                if (harvestInRun && File.GetLastWriteTime(name) < Process.GetCurrentProcess().StartTime)
                {
                    PlugIn.ModelCore.UI.WriteLine("   NOTE: {0} is from an earlier run and is not used.", name);
                    continue;
                }
                path = name;
                lastHarvestMap = year;
                break;
            }
            lastYearChecked = currentTime;  // this year's map may still come, after the fires
            if (path == null)
                return;

            ISiteVar<int> prescriptions = PlugIn.ModelCore.Landscape.NewSiteVar<int>();
            MapUtility.ReadMap(path, prescriptions);

            foreach (Zone zone in zones.Where(z => z.Target.Years > 0))
            {
                //  The rounding to whole burns carries over; the rest cannot be burned any more.
                double kept = Math.Min(zone.Balance, zone.BurnSites);
                zone.Dropped = zone.Balance - kept;
                zone.Balance = kept;
                zone.Sites.Clear();
            }

            foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
            {
                int number;
                if (zoneOfPrescription.TryGetValue(prescriptions[site], out number))
                {
                    SiteVars.RxZones[site] = number;
                    zones[number - 1].Sites.Add(site);
                }
                else
                    SiteVars.RxZones[site] = mapZones[site];
            }

            foreach (Zone zone in zones.Where(z => z.Target.Years > 0))
            {
                zone.HarvestSites = zone.Sites.Count;
                zone.AnnualSites = zone.Target.Fraction * zone.HarvestSites / zone.Target.Years;
                zone.YearsLeft = zone.Target.Years;
                PlugIn.ModelCore.UI.WriteLine("   Prescribed burn zone {0}: {1} harvested sites, {2:0.0} to burn over {3} years.",
                    zone.Target.Name, zone.HarvestSites, zone.Target.Fraction * zone.HarvestSites, zone.Target.Years);
            }
        }

        //---------------------------------------------------------------------

        private static bool CanBurn(Zone zone)
        {
            return zone.Target.Fraction > 0 && zone.Sites.Count > 0 && zone.Balance >= 0.5 * zone.BurnSites;
        }

        //---------------------------------------------------------------------

        /// <summary>
        /// The sites with a prescribed ignition weight, in weighted random order: the same as drawing
        /// them one by one in proportion to weight, without replacement (Efraimidis and Spirakis 2006).
        /// </summary>
        private static List<ActiveSite> ShuffleByWeight(List<ActiveSite> sites, int number)
        {
            List<KeyValuePair<double, ActiveSite>> keyed = new List<KeyValuePair<double, ActiveSite>>();
            foreach (ActiveSite site in sites)
            {
                double weight = SiteVars.RxFireWeight[site];
                if (weight > 0.0 && SiteVars.RxZones[site] == number)  // not taken over by a harvest zone
                    keyed.Add(new KeyValuePair<double, ActiveSite>(-Math.Log(1.0 - PlugIn.ModelCore.GenerateUniform()) / weight, site));
            }
            keyed.Sort((a, b) => a.Key.CompareTo(b.Key));
            return keyed.Select(k => k.Value).ToList();
        }

        //---------------------------------------------------------------------

        /// <summary>
        /// Selects the zone and site for the next burn.  Zones furthest behind their target are the
        /// most likely.  False when no zone is due a burn or has an unburned site to start one.
        /// </summary>
        public bool TrySelect(out ActiveSite site, out int burnSites)
        {
            site = new ActiveSite();
            burnSites = 0;
            while (true)
            {
                double total = 0.0;
                foreach (Zone zone in zones)
                    if (zone.Ignitions != null && CanBurn(zone))
                        total += zone.Balance;
                if (total <= 0.0)
                    return false;

                double draw = PlugIn.ModelCore.GenerateUniform() * total;
                Zone selected = null;
                foreach (Zone zone in zones)
                {
                    if (zone.Ignitions == null || !CanBurn(zone))
                        continue;
                    selected = zone;
                    draw -= zone.Balance;
                    if (draw < 0.0)
                        break;
                }

                while (selected.NextIgnition < selected.Ignitions.Count)
                {
                    site = selected.Ignitions[selected.NextIgnition++];
                    if (!SiteVars.Disturbed[site])
                    {
                        burnSites = selected.BurnSites;
                        return true;
                    }
                }
                selected.Ignitions = null;  // nowhere left to start a burn in this zone this year
            }
        }

        //---------------------------------------------------------------------

        public void RecordBurn(ActiveSite site, int sitesBurned)
        {
            Zone zone = zones[SiteVars.RxZones[site] - 1];
            zone.Balance -= sitesBurned;
            zone.SitesBurned += sitesBurned;
            zone.Fires++;
        }

        //---------------------------------------------------------------------

        /// <summary>Takes this year's prescribed burns out of the harvest zones and writes the log.</summary>
        public void EndYear(int currentTime)
        {
            foreach (Zone zone in zones.Where(z => z.Target.Years > 0 && z.Fires > 0))
            {
                List<ActiveSite> left = new List<ActiveSite>();
                foreach (ActiveSite site in zone.Sites)
                {
                    if (SiteVars.Intensity[site] > 0 && SiteVars.TypeOfIginition[site] == (int)IgnitionType.Rx)
                        SiteVars.RxZones[site] = mapZones[site];
                    else
                        left.Add(site);
                }
                zone.Sites = left;
            }
            WriteLog(currentTime);
            if (harvestMaps != null && lastHarvestMap < 0 && currentTime == PlugIn.ModelCore.EndTime)
                PlugIn.ModelCore.UI.WriteLine("   WARNING: No harvest prescription map {0} was found during the run, so no harvested sites were burned.", harvestMaps);
        }

        //---------------------------------------------------------------------

        private void WriteLog(int currentTime)
        {
            PlugIn.rxZonesLog.Clear();
            foreach (Zone zone in zones)
            {
                RxZonesLog row = new RxZonesLog();
                row.SimulationYear = currentTime;
                row.ZoneName = zone.Target.Name;
                row.ZoneSites = zone.Target.Years > 0 ? zone.HarvestSites : zone.Sites.Count;
                row.AnnualTargetSites = zone.Added;
                row.CarriedInSites = zone.CarriedIn;
                row.DroppedSites = zone.Dropped;
                row.SitesBurned = zone.SitesBurned;
                row.NumberFires = zone.Fires;
                row.CarriedOutSites = zone.Balance;
                PlugIn.rxZonesLog.AddObject(row);
            }
            PlugIn.rxZonesLog.WriteToFile();
        }
    }
}
