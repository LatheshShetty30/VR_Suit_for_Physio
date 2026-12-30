using System;
using System.Collections.Generic;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using UnityEngine;

public class MathsTests
{
    static Quaternion Head(float yawRight, float pitchUp, float rollRight) => Quaternion.Euler(-pitchUp, yawRight, -rollRight);

    [Test]
    public void AnglesUseRightAndUpAsPositive()
    {
        Assert.AreEqual(30, Angles.Yaw(Head(30, 0, 0)), 1e-3);
        Assert.AreEqual(20, Angles.Pitch(Head(0, 20, 0)), 1e-3);
        Assert.AreEqual(25, Angles.Roll(Head(0, 0, 25)), 1e-3);
        Assert.AreEqual(-30, Angles.Yaw(Head(-30, 10, 0)), 1e-3);
        Assert.AreEqual(15, Angles.Roll(Head(40, 10, 15)), 1e-2);
    }

    [Test]
    public void SmallRotationsAreNotRoundedToZero()
    {
        Assert.AreEqual(0.05, Angles.Between(Head(10, 0, 0), Head(10.05f, 0, 0)), 0.002);
        Assert.AreEqual(90, Angles.Between(Head(0, 0, 0), Head(90, 0, 0)), 1e-3);
    }

    [Test]
    public void AngularSpeedMatchesASteadyTurnAndRestartsCleanly()
    {
        var speed = new AngularSpeed();
        for (int i = 0; i <= 144; i++) speed.Update(Head(i * 0.5f, 0, 0), 1.0 / 72);
        Assert.AreEqual(36, speed.Value, 0.1);
        speed.Reset();
        Assert.AreEqual(0, speed.Update(Head(-80, 0, 0), 1.0 / 72));
    }

    [Test]
    public void ResampleInterpolatesUnevenTimes()
    {
        var result = Series.Resample(new[] { 0.0, 0.1, 0.4 }, new[] { 0.0, 1.0, 4.0 }, 10);
        CollectionAssert.AreEqual(new[] { 0.0, 1, 2, 3, 4 }, result.ConvertAll(v => Math.Round(v, 6)));
    }

    static List<double> Movement(double seconds, double amplitude, double wobble)
    {
        var speed = new List<double>();
        for (int i = 0; i <= (int)(seconds * 60); i++)
        {
            double s = i / (seconds * 60);
            double bell = 30 * s * s * (1 - s) * (1 - s); // minimum-jerk speed profile
            speed.Add(amplitude * Math.Max(0, bell + wobble * Math.Sin(2 * Math.PI * 6 * i / 60.0)));
        }
        return speed;
    }

    [Test]
    public void SparcRanksAJerkyMovementLowerAndIgnoresSize()
    {
        double smooth = Smoothness.Sparc(Movement(1.5, 1, 0), 60);
        double jerky = Smoothness.Sparc(Movement(1.5, 1, 0.4), 60);
        Assert.That(smooth, Is.InRange(-2.0, -1.2));
        Assert.Less(jerky, smooth - 0.2);
        Assert.AreEqual(smooth, Smoothness.Sparc(Movement(1.5, 40, 0), 60), 1e-9);
        Assert.IsNaN(Smoothness.Sparc(new double[50], 60));
    }

    [Test]
    public void RepNeedsBothThresholds()
    {
        var reps = new RepCounter(10, 4);
        foreach (var value in new[] { 0.0, 11, 9, 11, 5, 11 }) Assert.IsFalse(reps.Update(value));
        Assert.IsTrue(reps.Update(3));
        Assert.IsFalse(reps.Update(3));
        Assert.AreEqual(1, reps.Count);
    }

    [Test]
    public void ShoulderElevationFromStraightDownToOverhead()
    {
        var shoulder = Body.Shoulder(Side.Right);
        Assert.Greater(shoulder.x, 0);
        Assert.AreEqual(0, Body.ElevationDeg(shoulder, shoulder + Vector3.down), 1e-3);
        Assert.AreEqual(90, Body.ElevationDeg(shoulder, shoulder + Vector3.forward), 1e-3);
        Assert.AreEqual(180, Body.ElevationDeg(shoulder, shoulder + Vector3.up), 1e-3);
    }

    [Test]
    public void APoseWithoutAFrameTimeDoesNotCreateASpeedSpike()
    {
        var speed = new AngularSpeed();
        speed.Update(Quaternion.identity, 0); // the averaged starting pose
        Assert.AreEqual(0, speed.Update(Quaternion.Euler(0, 4, 0), 1.0 / 72), 1e-9);
    }
}
