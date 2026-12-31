// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Xunit;

namespace CozyLiving.Tests;

public sealed class DiscoBallUvTests {
	[Fact]
	public void Build_FromHangingStemClippedBulb_MatchesCenterRadiusAndOutwardWinding() {
		const int srcLon = 16;
		const int srcLat = 8;
		const float radius = 0.2129f;
		const float cx = 0.00021f;
		const float cy = 0f;
		const float cz = -0.5816f;

		List<DiscoVec3> srcVerts = new();
		for (int lat = 1; lat < srcLat; lat++) {
			double theta = Math.PI * lat / srcLat;
			float sinT = (float)Math.Sin(theta);
			float cosT = (float)Math.Cos(theta);
			for (int lon = 0; lon < srcLon; lon++) {
				double phi = 2.0 * Math.PI * lon / srcLon;
				srcVerts.Add(new DiscoVec3(
					cx + radius * sinT * (float)Math.Cos(phi),
					cy + radius * sinT * (float)Math.Sin(phi),
					cz + radius * cosT
				));
			}
		}
		srcVerts.Add(new DiscoVec3(cx, cy, cz - radius));

		const int cols = 64;
		const int rows = 32;
		DiscoBallMeshData mesh = DiscoBallMeshBuilder.Build(srcVerts.ToArray(), cols, rows);

		Assert.InRange(mesh.Center.X, cx - 0.001f, cx + 0.001f);
		Assert.InRange(mesh.Center.Y, cy - 0.001f, cy + 0.001f);
		Assert.InRange(mesh.Center.Z, cz - 0.001f, cz + 0.001f);
		Assert.InRange(mesh.Radius, radius - 0.001f, radius + 0.001f);

		int expectedVerts = (rows - 2) * cols * 4 + 2 * cols * 3;
		int expectedTris = ((rows - 2) * cols * 2 + 2 * cols) * 3;
		Assert.Equal(expectedVerts, mesh.Positions.Length);
		Assert.Equal(expectedVerts, mesh.Normals.Length);
		Assert.Equal(expectedVerts, mesh.Uvs.Length);
		Assert.Equal(expectedTris, mesh.Triangles.Length);

		// Every vertex lies on the sphere surface.
		for (int i = 0; i < mesh.Positions.Length; i++) {
			DiscoVec3 p = mesh.Positions[i];
			float dx = p.X - mesh.Center.X;
			float dy = p.Y - mesh.Center.Y;
			float dz = p.Z - mesh.Center.Z;
			float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
			Assert.InRange(dist, radius - 0.002f, radius + 0.002f);
		}

		// Every triangle has outward Unity winding, outward-aligned jittered normal, and UVs inside 1 tile cell.
		float maxDu = 1f / cols;
		float maxDv = 1f / rows;

		for (int t = 0; t < mesh.Triangles.Length; t += 3) {
			int i0 = mesh.Triangles[t];
			int i1 = mesh.Triangles[t + 1];
			int i2 = mesh.Triangles[t + 2];

			DiscoVec3 a = mesh.Positions[i0];
			DiscoVec3 b = mesh.Positions[i1];
			DiscoVec3 c = mesh.Positions[i2];

			float e1x = b.X - a.X;
			float e1y = b.Y - a.Y;
			float e1z = b.Z - a.Z;
			float e2x = c.X - a.X;
			float e2y = c.Y - a.Y;
			float e2z = c.Z - a.Z;

			float nx = e1y * e2z - e1z * e2y;
			float ny = e1z * e2x - e1x * e2z;
			float nz = e1x * e2y - e1y * e2x;

			float ox = (a.X + b.X + c.X) / 3f - mesh.Center.X;
			float oy = (a.Y + b.Y + c.Y) / 3f - mesh.Center.Y;
			float oz = (a.Z + b.Z + c.Z) / 3f - mesh.Center.Z;

			Assert.True(nx * ox + ny * oy + nz * oz > 0f, $"Triangle {t / 3} has inward winding.");

			float nLen = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
			DiscoVec3 storedN = mesh.Normals[i0];
			float align = (nx * storedN.X + ny * storedN.Y + nz * storedN.Z) / nLen;
			Assert.True(align > 0.985f, $"Triangle {t / 3} normal deviated too far: {align:F4}");

			DiscoVec2 uv0 = mesh.Uvs[i0];
			DiscoVec2 uv1 = mesh.Uvs[i1];
			DiscoVec2 uv2 = mesh.Uvs[i2];

			float minU = Math.Min(uv0.U, Math.Min(uv1.U, uv2.U));
			float maxU = Math.Max(uv0.U, Math.Max(uv1.U, uv2.U));
			float minV = Math.Min(uv0.V, Math.Min(uv1.V, uv2.V));
			float maxV = Math.Max(uv0.V, Math.Max(uv1.V, uv2.V));

			Assert.True(maxU - minU < maxDu, $"Triangle {t / 3} crosses column boundary: dU={maxU - minU:F4}");
			Assert.True(maxV - minV < maxDv, $"Triangle {t / 3} crosses row boundary: dV={maxV - minV:F4}");

			int colCell = (int)(minU * cols);
			int rowCell = (int)(minV * rows);
			Assert.Equal(colCell, (int)(maxU * cols));
			Assert.Equal(rowCell, (int)(maxV * rows));
		}
	}

	[Fact]
	public void CookieBuilder_ProjectsCrispSpotsAcrossAllSixFacesWithDarkBackground() {
		DiscoBallCookieBuilder.MirrorSpot[] spots = DiscoBallCookieBuilder.GenerateSpots(110, 0f, 0xD15C0001u);

		Assert.InRange(spots.Length, 95, 110);
		Assert.All(spots, s => Assert.True(s.Dy <= 0.94f));

		for (int face = 0; face < 6; face++) {
			float[] pixels = DiscoBallCookieBuilder.RenderFace(face, 128, spots);
			int bright = 0;
			int dark = 0;

			for (int i = 0; i < pixels.Length; i++) {
				Assert.InRange(pixels[i], 0f, 1f);
				if (pixels[i] >= 0.7f) bright++;
				if (pixels[i] <= 0.01f) dark++;
			}

			Assert.True(bright > 25, $"Face {face} had too few bright mirror spots ({bright}).");
			Assert.True(dark > pixels.Length * 3 / 4, $"Face {face} background was not mostly dark ({dark}/{pixels.Length}).");
		}
	}
}
