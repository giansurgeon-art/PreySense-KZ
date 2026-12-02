using System;
using System.Collections.Generic;

namespace PreySense.Mode;

/// <summary>One point of a fan's software curve: from <see cref="TemperatureC"/> up, request <see cref="DutyPercent"/>.</summary>
public sealed class FanCurvePoint
{
    public int TemperatureC { get; set; }
    public int DutyPercent { get; set; }

    public FanCurvePoint() { }
    public FanCurvePoint(int temperatureC, int dutyPercent)
    {
        TemperatureC = temperatureC;
        DutyPercent = dutyPercent;
    }

    public FanCurvePoint Copy() => new(TemperatureC, DutyPercent);
    public override string ToString() => $"{TemperatureC}°C → {DutyPercent}%";
}

/// <summary>
/// The one definition of a curve's request at a temperature, shared by the runtime follower and the editor graph.
/// Below the first point the lead-in holds; Stepped holds each point's request until the next point; Linear
/// ramps between consecutive points; past the last point the request plateaus.
/// </summary>
public static class FanCurveMath
{
    public const int MinCelsius = 40;
    public const int MaxCelsius = 100;
    public const int MaxPointsPerFan = 12;

    /// <summary>Index of the last point at or below <paramref name="temperature"/>; -1 while below the first point.</summary>
    public static int PointIndexAt(IReadOnlyList<FanCurvePoint> points, double temperature)
    {
        int index = -1;
        for (int i = 0; i < points.Count && temperature >= points[i].TemperatureC; i++) index = i;
        return index;
    }

    /// <summary>Exact request (0-100) at a temperature, before rounding.</summary>
    public static double DutyAt(IReadOnlyList<FanCurvePoint> points, int leadInPercent,
        FanCurveInterpolation interpolation, double temperature)
    {
        if (points.Count == 0) return Math.Clamp(leadInPercent, 0, 100);
        int index = PointIndexAt(points, temperature);
        if (index < 0) return Math.Clamp(leadInPercent, 0, 100);
        if (interpolation == FanCurveInterpolation.Stepped || index == points.Count - 1)
            return points[index].DutyPercent;
        var from = points[index];
        var to = points[index + 1];
        double span = to.TemperatureC - from.TemperatureC;
        if (span <= 0) return to.DutyPercent;
        return from.DutyPercent + (to.DutyPercent - from.DutyPercent) * (temperature - from.TemperatureC) / span;
    }

    /// <summary>Whole-percent request the runtime sends at an integer temperature.</summary>
    public static int RequestAt(IReadOnlyList<FanCurvePoint> points, int leadInPercent,
        FanCurveInterpolation interpolation, int temperature) =>
        Math.Clamp((int)Math.Round(DutyAt(points, leadInPercent, interpolation, temperature),
            MidpointRounding.AwayFromZero), 0, 100);

    /// <summary>
    /// Vertices (°C, %) tracing the curve exactly from <paramref name="fromC"/> to <paramref name="toC"/>; a jump
    /// appears as two vertices at the same temperature. The editor draws this, so it shows what the runtime does.
    /// </summary>
    public static IReadOnlyList<(double Celsius, double Duty)> Outline(IReadOnlyList<FanCurvePoint> points,
        int leadInPercent, FanCurveInterpolation interpolation, int fromC = MinCelsius, int toC = MaxCelsius)
    {
        var vertices = new List<(double, double)>();
        double lead = Math.Clamp(leadInPercent, 0, 100);
        vertices.Add((fromC, DutyAt(points, leadInPercent, interpolation, fromC)));
        double previousDuty = lead;
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point.TemperatureC <= fromC) { previousDuty = DutyAt(points, leadInPercent, interpolation, fromC); continue; }
            if (point.TemperatureC >= toC) break;
            // Arrive at the point's temperature on the previous segment, then jump if the request steps.
            double arriving = i == 0 || interpolation == FanCurveInterpolation.Stepped
                ? previousDuty
                : points[i].DutyPercent;
            vertices.Add((point.TemperatureC, arriving));
            if (Math.Abs(arriving - point.DutyPercent) > 0.001)
                vertices.Add((point.TemperatureC, point.DutyPercent));
            previousDuty = point.DutyPercent;
        }
        vertices.Add((toC, DutyAt(points, leadInPercent, interpolation, toC)));
        return vertices;
    }

    /// <summary>
    /// Sorts, clamps and de-duplicates points (unique whole °C, nudged up), caps the count, and keeps the
    /// request non-decreasing with temperature (a hotter point never asks for less cooling).
    /// </summary>
    public static List<FanCurvePoint> Normalize(IEnumerable<FanCurvePoint?>? source, ref int leadInPercent)
    {
        var points = new List<FanCurvePoint>();
        if (source != null)
            foreach (var point in source)
                if (point != null)
                    points.Add(new FanCurvePoint(Math.Clamp(point.TemperatureC, MinCelsius, MaxCelsius),
                        Math.Clamp(point.DutyPercent, 0, 100)));
        points.Sort((a, b) => a.TemperatureC.CompareTo(b.TemperatureC));
        var unique = new List<FanCurvePoint>();
        foreach (var point in points)
        {
            if (unique.Count > 0 && point.TemperatureC <= unique[^1].TemperatureC)
                point.TemperatureC = unique[^1].TemperatureC + 1;
            if (point.TemperatureC > MaxCelsius || unique.Count == MaxPointsPerFan) break;
            unique.Add(point);
        }
        leadInPercent = Math.Clamp(leadInPercent, 0, 100);
        int floor = leadInPercent;
        foreach (var point in unique)
        {
            point.DutyPercent = Math.Max(point.DutyPercent, floor);
            floor = point.DutyPercent;
        }
        return unique;
    }

    /// <summary>
    /// Converts the previous shared-stage format to one fan's points: stage i's request starts at stage i-1's
    /// rise temperature, the chain ends at the first disabled (127 °C) rise, and stage 0's request is the lead-in.
    /// </summary>
    public static (List<FanCurvePoint> Points, int LeadIn) FromStages(IReadOnlyList<FanStage> stages, bool gpu)
    {
        var points = new List<FanCurvePoint>();
        if (stages.Count == 0) return (points, 0);
        int leadIn = stages[0].DutyPercent(gpu);
        for (int i = 1; i < stages.Count && stages[i - 1].HasActiveRise(gpu); i++)
            points.Add(new FanCurvePoint(stages[i - 1].RiseCelsius(gpu), stages[i].DutyPercent(gpu)));
        return (Normalize(points, ref leadIn), leadIn);
    }
}
