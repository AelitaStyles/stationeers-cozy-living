// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace CozyLiving;

/// <summary>
/// Quantised 3-component integer vector used in <see cref="WoodFloorUvKey"/> to keep
/// GPU-instanced floor mesh cache lookups compact and invariant to floating-point noise.
/// </summary>
public readonly struct QuantizedVec3 : IEquatable<QuantizedVec3> {
	public readonly int X;
	public readonly int Y;
	public readonly int Z;

	public QuantizedVec3(int x, int y, int z) {
		X = x;
		Y = y;
		Z = z;
	}

	public bool Equals(QuantizedVec3 other) => X == other.X && Y == other.Y && Z == other.Z;

	public override bool Equals(object obj) => obj is QuantizedVec3 other && Equals(other);

	public override int GetHashCode() {
		unchecked {
			int hash = X;
			hash = (hash * 397) ^ Y;
			hash = (hash * 397) ^ Z;
			return hash;
		}
	}
}

/// <summary>
/// Cache key identifying a shared world-aligned wood floor mesh variant by source prefab mesh,
/// wood submesh mask, world basis orientation, and fractional tile origin modulo <see cref="WoodFloorUvMath.FloorTileMeters"/>.
/// </summary>
public readonly struct WoodFloorUvKey : IEquatable<WoodFloorUvKey> {
	public readonly int OriginalMeshId;
	public readonly int SubMeshMask;
	public readonly QuantizedVec3 BasisX;
	public readonly QuantizedVec3 BasisY;
	public readonly QuantizedVec3 BasisZ;
	public readonly QuantizedVec3 FracOrigin;

	public WoodFloorUvKey(
		int originalMeshId,
		int subMeshMask,
		QuantizedVec3 basisX,
		QuantizedVec3 basisY,
		QuantizedVec3 basisZ,
		QuantizedVec3 fracOrigin
	) {
		OriginalMeshId = originalMeshId;
		SubMeshMask = subMeshMask;
		BasisX = basisX;
		BasisY = basisY;
		BasisZ = basisZ;
		FracOrigin = fracOrigin;
	}

	public bool Equals(WoodFloorUvKey other) =>
		OriginalMeshId == other.OriginalMeshId
		&& SubMeshMask == other.SubMeshMask
		&& BasisX.Equals(other.BasisX)
		&& BasisY.Equals(other.BasisY)
		&& BasisZ.Equals(other.BasisZ)
		&& FracOrigin.Equals(other.FracOrigin);

	public override bool Equals(object obj) => obj is WoodFloorUvKey other && Equals(other);

	public override int GetHashCode() {
		unchecked {
			int hash = OriginalMeshId;
			hash = (hash * 397) ^ SubMeshMask;
			hash = (hash * 397) ^ BasisX.GetHashCode();
			hash = (hash * 397) ^ BasisY.GetHashCode();
			hash = (hash * 397) ^ BasisZ.GetHashCode();
			hash = (hash * 397) ^ FracOrigin.GetHashCode();
			return hash;
		}
	}
}

/// <summary>
/// Pure-C# world-space UV projection and tile-origin quantisation helpers for wood flooring.
/// </summary>
public static class WoodFloorUvMath {
	/// <summary>
	/// World metres per UV repeat on wood floor prefabs (all four <c>StructureFloorFancy*</c>
	/// meshes span 2 m with UVs from 0 to 2, i.e. 1 m per texture tile).
	/// </summary>
	public const float FloorTileMeters = 1.0f;

	/// <summary>Fixed-point scale used when quantising basis vectors and fractional tile offsets.</summary>
	public const int QuantizeScale = 1000;

	/// <summary>Quantises a basis vector component to fixed-point milli-units.</summary>
	public static int QuantizeAxis(float value) => (int)Math.Round(value * QuantizeScale, MidpointRounding.AwayFromZero);

	/// <summary>
	/// Quantises <paramref name="worldCoord"/> modulo <paramref name="tileMeters"/> into
	/// <c>[0, QuantizeScale - 1]</c>, snapping tiny signed floating-point noise around integers to zero.
	/// </summary>
	public static int QuantizeTileFrac(float worldCoord, float tileMeters) {
		int scaled = (int)Math.Round((worldCoord / tileMeters) * QuantizeScale, MidpointRounding.AwayFromZero);
		int rem = scaled % QuantizeScale;
		return rem < 0 ? rem + QuantizeScale : rem;
	}

	/// <summary>Converts a quantised fractional tile index back to world metres.</summary>
	public static float UnquantizeTileFrac(int quantizedFrac, float tileMeters) =>
		(quantizedFrac / (float)QuantizeScale) * tileMeters;

	/// <summary>
	/// Projects a world-space point and surface normal onto repeating box-mapped UV coordinates
	/// so wood flooring patterns keep a consistent world orientation across rotated edges and corners.
	/// </summary>
	public static void ProjectWorldUv(
		float wx,
		float wy,
		float wz,
		float nx,
		float ny,
		float nz,
		float tileMeters,
		out float u,
		out float v
	) {
		float ax = Math.Abs(nx);
		float ay = Math.Abs(ny);
		float az = Math.Abs(nz);

		if (ay >= ax && ay >= az) {
			u = wx / tileMeters;
			v = wz / tileMeters;
			return;
		}
		if (az >= ax) {
			u = wx / tileMeters;
			v = wy / tileMeters;
			return;
		}
		u = wz / tileMeters;
		v = wy / tileMeters;
	}
}
