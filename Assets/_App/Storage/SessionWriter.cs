using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using PhysioVR.Contracts;
using UnityEngine;

namespace PhysioVR.Storage
{
    /// <summary>
    /// Writes one session's movement and events as they happen. Handed to Windows about once a second, so a crash of the
    /// app loses about a second. If the disk fails, one call throws and the writer closes; later calls do nothing.
    /// </summary>
    public sealed class SessionWriter : IDisposable
    {
        const string PoseColumns = "{0}_x_m,{0}_y_m,{0}_z_m,{0}_qx,{0}_qy,{0}_qz,{0}_qw";
        const string HandColumns = "{0}_tracked," + PoseColumns + ",{0}_trigger,{0}_grip";

        readonly Stopwatch sinceFlush = Stopwatch.StartNew();
        readonly char[] number = new char[400]; // the longest fixed-point double has about 320 characters
        StreamWriter motion, events;

        internal SessionWriter(string folder)
        {
            try
            {
                motion = Open(Path.Combine(folder, "motion.csv"));
                events = Open(Path.Combine(folder, "events.csv"));
                motion.WriteLine("time_s,delta_s," + string.Format(PoseColumns, "head") + "," +
                                 string.Format(HandColumns, "left") + "," + string.Format(HandColumns, "right"));
                events.WriteLine("time_s,event,value");
                motion.Flush();
                events.Flush();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static StreamWriter Open(string path) =>
            new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), Files.Utf8, 16384)
            { NewLine = "\r\n" };

        public void Sample(in FrameInput input)
        {
            if (motion == null) return;
            try
            {
                Number(input.Time, "F4");
                motion.Write(',');
                Number(input.DeltaTime, "F5");
                WritePose(input.Head, true);
                WriteHand(input.Left);
                WriteHand(input.Right);
                motion.WriteLine();
                if (sinceFlush.ElapsedMilliseconds < 1000) return;
                motion.Flush();
                sinceFlush.Restart();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Event(double time, string name, double value)
        {
            if (events == null) return;
            try
            {
                events.WriteLine(Csv.Number(Math.Round(time, 4)) + "," + Csv.Text(name) + "," + Csv.Number(value));
                events.Flush(); // rare, and the most useful lines after a crash
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            StreamWriter m = motion, e = events;
            motion = events = null;
            Close(m);
            Close(e);
        }

        // Stopping a session must not fail because the disk is full, so this only warns.
        static void Close(StreamWriter writer)
        {
            if (writer == null) return;
            try
            {
                writer.Dispose();
            }
            catch (IOException)
            {
                UnityEngine.Debug.LogWarning("The last second of a session recording could not be written.");
            }
        }

        void WriteHand(in HandInput hand)
        {
            motion.Write(hand.Tracked ? ",1" : ",0");
            WritePose(hand.Pose, hand.Tracked);
            motion.Write(',');
            Number(hand.Trigger, "F3");
            motion.Write(',');
            Number(hand.Grip, "F3");
        }

        void WritePose(in Pose pose, bool known)
        {
            if (!known) // the last pose of an untracked controller is not a measurement
            {
                motion.Write(",,,,,,,");
                return;
            }
            Field(pose.position.x, "F5");
            Field(pose.position.y, "F5");
            Field(pose.position.z, "F5");
            Field(pose.rotation.x, "F6");
            Field(pose.rotation.y, "F6");
            Field(pose.rotation.z, "F6");
            Field(pose.rotation.w, "F6");
        }

        void Field(double value, string format)
        {
            motion.Write(',');
            Number(value, format);
        }

        // Uses the shared buffer: 29 numbers per frame would otherwise be 29 strings for the garbage collector.
        void Number(double value, string format)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return; // empty cell
            if (value.TryFormat(number, out int length, format, CultureInfo.InvariantCulture)) motion.Write(number, 0, length);
        }
    }
}
