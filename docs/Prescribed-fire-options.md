# Prescribed fire options: burn targets and severity limit

Social Climate Fire DS (Density Succession version) only. All of these are optional. Without them, prescribed fire works as before.

```
MaximumRxFireIntensity 1
LimitRxFireMortality   yes                        << 1. severity limit
...
TargetRxSize 40
RxZonesMap   management_zones.tif

RxZoneTargets                                     << 2. targets by zone
>> Zone          Percent/yr   Burn ha   Map codes
   Park_F01         2.5%         40      701 801
   YellowPine       1.5%         40      1501-1541 1601-1641

RxHarvestMaps   harvest/prescripts-{timestep}.img << 3. targets after harvest

RxHarvestTargets
>> Zone          Percent of harvested sites   Burn ha   Years   Prescription map codes
   Thinned              50%                     40       10      2 3

MaximumSpreadAreaB0 100
```

The order is fixed: `LimitRxFireMortality` follows `MaximumRxFireIntensity`, and the tables follow `TargetRxSize` as shown. Tables 2 and 3 can be used together or alone.

## 1. Severity limit

`MaximumRxFireIntensity` limits the reported intensity of prescribed fires but not their tree mortality, which is calculated from site severity (dNBR).
`LimitRxFireMortality yes` also limits that severity to `MaximumRxFireIntensity` x 100, so an intensity limit of 1 means a severity of at most 100. The default is `no`.

## 2. Targets by zone (RxZoneTargets)

Requires `RxZonesMap`.

| Column | Meaning |
|---|---|
| Zone | A name, used once. |
| Percent/yr | Share of the zone's active sites to burn with prescribed fire each year, on average. |
| Burn ha | Size of one burn, rounded to whole sites. |
| Map codes | One or more `RxZonesMap` values or ranges. A code can be in only one zone. Codes in no zone get no prescribed fire from this table. |

A burn spreads over all of its zone's map codes and never outside them. Give each fireshed its own row to treat firesheds equally.

## 3. Targets after harvest (RxHarvestTargets)

`RxHarvestMaps` names the prescription maps of a harvest extension, with `{timestep}` for the year. They act as a zone layer that changes during the run.

| Column | Meaning |
|---|---|
| Percent of harvested sites | Share of the sites in each new map to burn. |
| Years | The burning is spread evenly over this many years, starting in the year the map is read. |
| Prescription map codes | Values in the prescription maps: 0 is inactive, 1 is not harvested, and 2 onwards are the prescriptions in the order of the harvest input file. |

- Each year the extension looks for a new map. If fire runs before harvest in the scenario file, a map is read one year later.
- Each new map replaces the one before. Burning still owed on the old map is dropped, except for up to one burn, and is written to the log.
- A harvested site leaves the layer once a prescribed fire burns it. Until then it is not part of any `RxZoneTargets` zone.
- Burns stay on harvested sites of the same row, so they are small where harvest is scattered. Allow for that in `NumberRxDailyFires`.
- With a harvest extension in the scenario, maps left by an earlier run are ignored. Without one, existing maps are used as input.

## How burns are placed

- Each zone has a balance of sites to burn. It grows by the target, and each burn takes off the sites it burned. Only prescribed fire counts, not wildfire.
- A burn can start while the balance is at least half a burn. A small zone therefore burns every few years instead of a site or two every year.
- Area that could not be burned (weather, season, daily limit) is carried into the next years.
- On each day that meets the prescribed fire weather and season limits, up to `NumberRxDailyFires` burns start on the whole landscape. Zones furthest behind are the most likely to be picked.
- Within a zone, starts are drawn in proportion to `RxIgnitionsMap`. A constant map gives every site the same chance.
- `NumberRxAnnualFires` and `TargetRxSize` must still be in the file but are not used with either table.
- In `RxZoneTargets` a site can burn again at any time; there is no minimum interval.

## Output

`socialclimatefire-rx-zones-log.csv` has one row per zone and year: zone size, target added that year, sites carried in, dropped, burned and carried out (negative means burned ahead), and number of fires.
For harvest targets, zone size is the number of sites in the latest map.
