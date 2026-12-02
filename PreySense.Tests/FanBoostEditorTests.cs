using PreySense.Frontend.Controls;
using PreySense.Mode;

namespace PreySense.Tests;

[TestClass]
public class FanBoostEditorTests
{
    private static List<FanCurvePoint> P(params (int C, int D)[] points) =>
        points.Select(point => new FanCurvePoint(point.C, point.D)).ToList();

    private static (int, int)[] Shape(List<FanCurvePoint> points) =>
        points.Select(point => (point.TemperatureC, point.DutyPercent)).ToArray();

    [TestMethod]
    public void EditingAPointStaysBetweenItsNeighboursWithoutMovingThem()
    {
        var points = P((50, 20), (60, 40), (70, 60));
        Assert.IsTrue(WpfFanCurveControl.SetPoint(points, leadIn: 10, index: 1, celsius: 90, duty: 95));
        CollectionAssert.AreEqual(new[] { (50, 20), (69, 60), (70, 60) }, Shape(points), "°C and % clamp to the neighbours.");
        Assert.IsTrue(WpfFanCurveControl.SetPoint(points, leadIn: 10, index: 0, celsius: 10, duty: 0));
        CollectionAssert.AreEqual(new[] { (40, 10), (69, 60), (70, 60) }, Shape(points), "The first point never drops below the lead-in.");
        Assert.IsFalse(WpfFanCurveControl.SetPoint(points, 10, 0, 40, 10), "No change reports false.");
    }

    [TestMethod]
    public void LeadInIsBoundedByTheFirstPoint()
    {
        var points = P((50, 30));
        Assert.AreEqual((0, 30), WpfFanCurveControl.DutyBounds(points, 0, WpfFanCurveControl.LeadInIndex));
    }

    [TestMethod]
    public void AddingAPointUsesAFreeTemperatureAndKeepsTheCurveRising()
    {
        var points = P((50, 20), (60, 40));
        int index = WpfFanCurveControl.AddPoint(points, leadIn: 0, celsius: 55, duty: 90);
        Assert.AreEqual(1, index);
        CollectionAssert.AreEqual(new[] { (50, 20), (55, 40), (60, 40) }, Shape(points));

        index = WpfFanCurveControl.AddPoint(points, leadIn: 0, celsius: 55, duty: 30);
        Assert.AreEqual(56, points[index].TemperatureC, "A taken °C moves to the nearest free one.");
    }

    [TestMethod]
    public void AddingStopsAtTheMaximumPointCount()
    {
        var points = Enumerable.Range(0, FanCurveMath.MaxPointsPerFan).Select(i => new FanCurvePoint(40 + i * 5, 0)).ToList();
        Assert.AreEqual(-1, WpfFanCurveControl.AddPoint(points, 0, 42, 10));
        Assert.HasCount(FanCurveMath.MaxPointsPerFan, points);
    }

    [TestMethod]
    public void TemperatureBoundsKeepPointsUniqueAndInRange()
    {
        var points = P((50, 0), (51, 0), (60, 0));
        Assert.AreEqual((40, 50), WpfFanCurveControl.TemperatureBounds(points, 0));
        Assert.AreEqual((51, 59), WpfFanCurveControl.TemperatureBounds(points, 1));
        Assert.AreEqual((52, 100), WpfFanCurveControl.TemperatureBounds(points, 2));
    }
}
