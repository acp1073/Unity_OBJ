using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

public sealed class BvhClip
{
    public sealed class Joint
    {
        public string Name { get; internal set; }
        public int Parent { get; internal set; }
        public Vector3 Offset { get; internal set; }
        public bool IsEndSite { get; internal set; }
        internal int FirstChannel;
        internal int[] Channels;
    }

    private static readonly string[] ChannelNames =
    {
        "Xposition", "Yposition", "Zposition", "Xrotation", "Yrotation", "Zrotation"
    };

    private static readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };
    private readonly List<Joint> joints = new List<Joint>();
    private int channelCount;
    private float[] samples;

    public IReadOnlyList<Joint> Joints => joints;
    public int FrameCount { get; private set; }
    public float FrameTime { get; private set; }

    public static BvhClip Parse(string source)
    {
        var reader = new TokenReader(source);
        var clip = new BvhClip();
        reader.Expect("HIERARCHY");
        reader.Expect("ROOT");
        clip.ReadJoint(reader, -1, reader.Next(), false, 0);
        reader.Expect("MOTION");
        reader.Expect("Frames");
        reader.Expect(":");
        clip.FrameCount = reader.Integer();
        reader.Expect("Frame");
        reader.Expect("Time");
        reader.Expect(":");
        clip.FrameTime = reader.Number();
        if (clip.FrameCount < 1 || clip.FrameTime <= 0 || clip.channelCount == 0)
            throw new FormatException("Expected positive frame count, frame time and at least one channel.");

        long count = (long)clip.FrameCount * clip.channelCount;
        if (count > reader.RemainingCharacters)
            throw new FormatException("Motion data is shorter than declared.");
        clip.samples = new float[(int)count];
        for (int i = 0; i < clip.samples.Length; i++)
            clip.samples[i] = reader.Number();
        if (reader.HasToken)
            throw new FormatException("Extra data after the declared motion frames.");
        return clip;
    }

    private void ReadJoint(TokenReader reader, int parent, string name, bool endSite, int depth)
    {
        if (depth > 256)
            throw new FormatException("Skeleton hierarchy exceeds 256 levels.");
        reader.Expect("{");
        reader.Expect("OFFSET");
        var joint = new Joint
        {
            Name = name, Parent = parent, IsEndSite = endSite,
            Offset = new Vector3(reader.Number(), reader.Number(), reader.Number()),
            FirstChannel = channelCount
        };
        int index = joints.Count;
        joints.Add(joint);
        int count = 0;
        if (!endSite)
        {
            reader.Expect("CHANNELS");
            count = reader.Integer();
            if (count < 0 || count > ChannelNames.Length)
                throw new FormatException("Invalid CHANNELS count at " + name);
        }
        joint.Channels = new int[count];
        int usedChannels = 0;
        for (int i = 0; i < count; i++)
        {
            string token = reader.Next();
            int channel = Array.FindIndex(ChannelNames, item => string.Equals(item, token, StringComparison.OrdinalIgnoreCase));
            if (channel < 0 || (usedChannels & (1 << channel)) != 0)
                throw new FormatException("Invalid or repeated channel at " + name + ": " + token);
            usedChannels |= 1 << channel;
            joint.Channels[i] = channel;
        }
        channelCount += count;
        while (true)
        {
            string token = reader.Next();
            if (token == "}") return;
            if (!endSite && token.Equals("JOINT", StringComparison.OrdinalIgnoreCase))
                ReadJoint(reader, index, reader.Next(), false, depth + 1);
            else if (!endSite && token.Equals("End", StringComparison.OrdinalIgnoreCase))
            {
                reader.Expect("Site");
                ReadJoint(reader, index, name + " End Site", true, depth + 1);
            }
            else
                throw new FormatException("Unexpected hierarchy token: " + token);
        }
    }

    // Forward kinematics in BVH units. Reflection across X converts the
    // usual right-handed Y-up BVH basis to the Unity preview basis.
    public void Evaluate(int frame, Vector3[] positions, Quaternion[] rotations, float horizontalMotion = 1f)
    {
        int start = Mathf.Clamp(frame, 0, FrameCount - 1) * channelCount;
        for (int i = 0; i < joints.Count; i++)
        {
            Joint joint = joints[i];
            Vector3 p = new Vector3(-joint.Offset.x, joint.Offset.y, joint.Offset.z);
            Quaternion q = Quaternion.identity;
            for (int j = 0; j < joint.Channels.Length; j++)
            {
                int channel = joint.Channels[j];
                float value = samples[start + joint.FirstChannel + j];
                if (channel < 3)
                {
                    if (i == 0 && channel != 1)
                    {
                        float initial = samples[joint.FirstChannel + j];
                        value = initial + (value - initial) * horizontalMotion;
                    }
                    p += q * (Axes[channel] * (channel == 0 ? -value : value));
                }
                else
                    q *= Quaternion.AngleAxis(channel == 3 ? value : -value, Axes[channel - 3]);
            }
            int parent = joint.Parent;
            positions[i] = parent < 0 ? p : positions[parent] + rotations[parent] * p;
            rotations[i] = parent < 0 ? q : rotations[parent] * q;
        }
    }

    private sealed class TokenReader
    {
        private static readonly Regex Tokens = new Regex(@"[^\s{}:]+|[{}:]");
        private readonly string source;
        private Match token;

        public TokenReader(string source)
        {
            this.source = source.TrimStart('\uFEFF');
            token = Tokens.Match(this.source);
        }

        public bool HasToken => token.Success;
        public int RemainingCharacters => token.Success ? source.Length - token.Index : 0;

        public string Next()
        {
            if (!token.Success) throw new FormatException("Unexpected end of BVH file.");
            string result = token.Value;
            token = token.NextMatch();
            return result;
        }

        public void Expect(string expected)
        {
            string actual = Next();
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Expected " + expected + ", found " + actual + ".");
        }

        public int Integer()
        {
            if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                return value;
            throw new FormatException("Expected an integer.");
        }

        public float Number()
        {
            string raw = Next();
            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
                !float.IsNaN(value) && !float.IsInfinity(value))
                return value;
            throw new FormatException("Invalid BVH number: " + raw);
        }
    }
}
