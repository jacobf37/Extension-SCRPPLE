using Landis.Library.Metadata;

namespace Landis.Extension.SocialClimateFire
{
    /// <summary>Prescribed burning by zone and year.  Written only with prescribed burn targets.</summary>
    public class RxZonesLog
    {
        [DataFieldAttribute(Unit = FieldUnits.Year, Desc = "Simulation Year")]
        public int SimulationYear { set; get; }

        [DataFieldAttribute(Desc = "Prescribed Burn Zone")]
        public string ZoneName { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Active Sites in the Zone (harvest targets: sites in the latest harvest map)")]
        public int ZoneSites { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Sites to Burn per Year", Format = "0.00")]
        public double AnnualTargetSites { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Sites Still to Burn from Earlier Years (negative: burned ahead)", Format = "0.00")]
        public double CarriedInSites { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Sites Not Burned before the Next Harvest Map Replaced Them", Format = "0.00")]
        public double DroppedSites { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Sites Burned by Prescribed Fires")]
        public int SitesBurned { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Number of Prescribed Fires")]
        public int NumberFires { set; get; }

        [DataFieldAttribute(Unit = FieldUnits.Count, Desc = "Sites Left to Burn in Later Years (negative: burned ahead)", Format = "0.00")]
        public double CarriedOutSites { set; get; }
    }
}
