## Effective wind speed (Nelson 2002, Eq. 5), calculated as the extension does in
## FireEvent.CalculateEffectiveWindSpeed. Use it for every spread fit, so that
## SpreadProbabilityB3 and MaximumSpreadAreaB2 are fitted to the variable they multiply.
##
##   wind_kmh       wind speed, km/h (the climate library converts its m/s input to km/h)
##   wind_to        direction the wind blows TOWARD, degrees clockwise from north. Weather data
##                  usually give the direction it blows FROM: add 180 (the climate library does).
##   slope_deg      slope in DEGREES, not percent: see percent_to_degrees()
##   uphill_azimuth direction of uphill, degrees clockwise from north (aspect + 180)
##   buoyancy       10, 25 or 50 when the source cell's intensity is 1-3, 4-6 or 7-10.
##                  Perimeters do not give intensity. Take it from burn severity where possible
##                  (dNBR / 100, see buoyancy_from_intensity()); otherwise compare all three.
##
## The extension uses the slope and azimuth of the burning cell, not of the neighbor being tested.

effective_wind_speed <- function(wind_kmh, wind_to, slope_deg, uphill_azimuth, buoyancy = 25) {
  if (any(slope_deg < 0 | slope_deg > 90, na.rm = TRUE))
    stop("slope_deg must be 0 to 90 degrees. Is the slope in percent?")
  u <- wind_kmh / buoyancy
  s <- sin(slope_deg * pi / 180)
  angle <- (wind_to - uphill_azimuth) * pi / 180
  ## pmax guards against tiny negative values from rounding
  buoyancy * sqrt(pmax(u^2 + 2 * u * s * cos(angle) + s^2, 0))
}

percent_to_degrees <- function(slope_percent) atan(slope_percent / 100) * 180 / pi

buoyancy_from_intensity <- function(intensity) ifelse(intensity > 6, 50, ifelse(intensity > 3, 25, 10))
