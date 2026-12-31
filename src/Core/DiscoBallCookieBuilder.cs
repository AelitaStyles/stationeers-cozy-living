// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace CozyLiving;

/// <summary>
/// Generates spherical mirror-spot patterns for Unity <c>Cubemap</c> point-light cookies so
/// a spinning disco ball projects crisp dancing mirror-tile spots across walls, ceilings, and floors.
/// </summary>
internal static class DiscoBallCookieBuilder {
	internal const int FaceSize = 128;

	private const float GoldenAngle = 2.39996323f;
	private const float StemExclusionCos = 0.94f;
	private const float CandidateFaceCos = 0.30f;

	/// <summary>One reflected mirror spot on the unit sphere with local tangent axes for a crisp square shape.</summary>
	internal readonly struct MirrorSpot {
		public readonly float Dx;
		public readonly float Dy;
		public readonly float Dz;
		public readonly float Tx;
		public readonly float Ty;
		public readonly float Tz;
		public readonly float Bx;
		public readonly float By;
		public readonly float Bz;
		public readonly float HalfAngle;
		public readonly float Brightness;

		public MirrorSpot(
			float dx, float dy, float dz,
			float tx, float ty, float tz,
			float bx, float by, float bz,
			float halfAngle,
			float brightness
		) {
			Dx = dx;
			Dy = dy;
			Dz = dz;
			Tx = tx;
			Ty = ty;
			Tz = tz;
			Bx = bx;
			By = by;
			Bz = bz;
			HalfAngle = halfAngle;
			Brightness = brightness;
		}
	}

	/// <summary>
	/// Builds <paramref name="spotCount"/> evenly distributed mirror-reflection spot directions
	/// around the unit sphere using a Fibonacci spiral, omitting the straight-up stem mount cap.
	/// </summary>
	public static MirrorSpot[] GenerateSpots(int spotCount, float phaseOffsetRadians, uint seed) {
		List<MirrorSpot> spots = new(spotCount);
		uint state = seed != 0u ? seed : 0xD15C0B01u;

		for (int i = 0; i < spotCount; i++) {
			float t = (i + 0.5f) / spotCount;
			float y = 1f - 2f * t;
			if (y > StemExclusionCos) {
				continue;
			}

			float r = (float)Math.Sqrt(Math.Max(0f, 1f - y * y));
			float jitterPhi = (NextFloat(ref state) - 0.5f) * 0.14f;
			float phi = i * GoldenAngle + phaseOffsetRadians + jitterPhi;

			float dx = r * (float)Math.Cos(phi);
			float dz = r * (float)Math.Sin(phi);
			float dy = y;

			BuildSpotTangentFrame(dx, dy, dz, out float tx, out float ty, out float tz, out float bx, out float by, out float bz);
			float halfAngle = 0.022f + NextFloat(ref state) * 0.011f;
			float brightness = 0.78f + NextFloat(ref state) * 0.22f;
			spots.Add(new MirrorSpot(dx, dy, dz, tx, ty, tz, bx, by, bz, halfAngle, brightness));
		}

		return spots.ToArray();
	}

	/// <summary>
	/// Renders one <paramref name="faceSize"/> by <paramref name="faceSize"/> cubemap face
	/// (face indices 0..5 matching Unity <c>CubemapFace</c>: +X, -X, +Y, -Y, +Z, -Z) into an intensity array in [0, 1].
	/// </summary>
	public static float[] RenderFace(int faceIndex, int faceSize, MirrorSpot[] spots) {
		float[] pixels = new float[faceSize * faceSize];
		if (spots == null || spots.Length == 0 || faceSize <= 0) {
			return pixels;
		}

		GetFaceCenter(faceIndex, out float fcx, out float fcy, out float fcz);
		List<MirrorSpot> candidates = FilterSpotsForFace(spots, fcx, fcy, fcz);
		if (candidates.Count == 0) {
			return pixels;
		}

		float invSize = 2f / faceSize;
		for (int py = 0; py < faceSize; py++) {
			float v = (py + 0.5f) * invSize - 1f;
			int rowOffset = py * faceSize;
			for (int px = 0; px < faceSize; px++) {
				float u = (px + 0.5f) * invSize - 1f;
				MapFaceUvToDirection(faceIndex, u, v, out float dx, out float dy, out float dz);
				pixels[rowOffset + px] = EvaluateSpots(dx, dy, dz, candidates);
			}
		}

		return pixels;
	}

	private static List<MirrorSpot> FilterSpotsForFace(MirrorSpot[] spots, float fcx, float fcy, float fcz) {
		List<MirrorSpot> candidates = new(spots.Length / 3);
		for (int i = 0; i < spots.Length; i++) {
			MirrorSpot s = spots[i];
			float dot = s.Dx * fcx + s.Dy * fcy + s.Dz * fcz;
			if (dot > CandidateFaceCos) {
				candidates.Add(s);
			}
		}
		return candidates;
	}

	private static float EvaluateSpots(float dx, float dy, float dz, List<MirrorSpot> candidates) {
		float best = 0f;
		for (int i = 0; i < candidates.Count; i++) {
			MirrorSpot s = candidates[i];
			float cosA = dx * s.Dx + dy * s.Dy + dz * s.Dz;
			if (cosA < 0.985f) {
				continue;
			}

			// Project onto the spot's local tangent plane for crisp rounded-square mirror-tile reflections.
			float localU = Math.Abs(dx * s.Tx + dy * s.Ty + dz * s.Tz);
			float localV = Math.Abs(dx * s.Bx + dy * s.By + dz * s.Bz);
			float chebyshev = localU > localV ? localU : localV;
			float radial = (float)Math.Sqrt(localU * localU + localV * localV);
			float dist = chebyshev * 0.72f + radial * 0.28f;

			if (dist >= s.HalfAngle) {
				continue;
			}

			float norm = dist / s.HalfAngle;
			float edge = norm <= 0.62f ? 1f : 1f - (norm - 0.62f) / 0.38f;
			float intensity = edge * edge * s.Brightness;
			if (intensity > best) {
				best = intensity;
			}
		}
		return best;
	}

	private static void BuildSpotTangentFrame(
		float dx, float dy, float dz,
		out float tx, out float ty, out float tz,
		out float bx, out float by, out float bz
	) {
		float rx = Math.Abs(dy) < 0.9f ? 0f : 1f;
		float ry = Math.Abs(dy) < 0.9f ? 1f : 0f;
		float rz = 0f;

		tx = ry * dz - rz * dy;
		ty = rz * dx - rx * dz;
		tz = rx * dy - ry * dx;
		float tLen = (float)Math.Sqrt(tx * tx + ty * ty + tz * tz);
		if (tLen > 1e-6f) {
			tx /= tLen;
			ty /= tLen;
			tz /= tLen;
		}

		bx = dy * tz - dz * ty;
		by = dz * tx - dx * tz;
		bz = dx * ty - dy * tx;
	}

	private static void GetFaceCenter(int faceIndex, out float x, out float y, out float z) {
		switch (faceIndex) {
			case 0: x = 1f; y = 0f; z = 0f; return;
			case 1: x = -1f; y = 0f; z = 0f; return;
			case 2: x = 0f; y = 1f; z = 0f; return;
			case 3: x = 0f; y = -1f; z = 0f; return;
			case 4: x = 0f; y = 0f; z = 1f; return;
			default: x = 0f; y = 0f; z = -1f; return;
		}
	}

	private static void MapFaceUvToDirection(int faceIndex, float u, float v, out float dx, out float dy, out float dz) {
		float x;
		float y;
		float z;
		switch (faceIndex) {
			case 0: x = 1f; y = -v; z = -u; break;
			case 1: x = -1f; y = -v; z = u; break;
			case 2: x = u; y = 1f; z = v; break;
			case 3: x = u; y = -1f; z = -v; break;
			case 4: x = u; y = -v; z = 1f; break;
			default: x = -u; y = -v; z = -1f; break;
		}

		float invLen = 1f / (float)Math.Sqrt(x * x + y * y + z * z);
		dx = x * invLen;
		dy = y * invLen;
		dz = z * invLen;
	}

	private static float NextFloat(ref uint state) {
		state ^= state << 13;
		state ^= state >> 17;
		state ^= state << 5;
		return (state & 0xFFFFu) / 65535f;
	}
}
