// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace CozyLiving;

/// <summary>Descriptor for a preset or custom internet radio station.</summary>
public readonly struct RadioStationInfo {
	/// <summary>Station display name.</summary>
	public readonly string Name;

	/// <summary>Short region or genre tag (e.g. <c>UK</c>, <c>DE</c>, <c>NZ</c>, <c>SPACE</c>).</summary>
	public readonly string Tag;

	/// <summary>Direct HTTP/HTTPS stream or playlist URL.</summary>
	public readonly string Url;

	/// <summary><c>true</c> when this station is a built-in preset rather than a custom URL.</summary>
	public readonly bool IsPreset;

	/// <summary>Creates a station descriptor.</summary>
	public RadioStationInfo(string name, string tag, string url, bool isPreset) {
		Name = MusicFormatValidator.SanitizeDisplayName(name);
		Tag = string.IsNullOrWhiteSpace(tag) ? "WEB" : tag.Trim().ToUpperInvariant();
		Url = url?.Trim() ?? string.Empty;
		IsPreset = isPreset;
	}
}

/// <summary>
/// Curated 42-station global preset catalogue of live-verified MP3, AAC, and HLS internet radio streams.
/// </summary>
public static class RadioPresetCatalogue {
	/// <summary>Built-in preset radio stations spanning UK, Germany, US/Canada, AU/NZ, wider Europe, SomaFM, Nightride FM, and Demoscene.</summary>
	public static readonly RadioStationInfo[] Presets = {
		// UK
		new("Trans Radio UK", "UK", "https://streamer.radio.co/s85ebb74c4/listen", true),
		new("BBC Radio 1", "UK", "https://as-hls-ww-live.akamaized.net/pool_01505109/live/ww/bbc_radio_one/bbc_radio_one.isml/bbc_radio_one-audio=96000.norewind.m3u8", true),
		new("BBC Radio 2", "UK", "https://as-hls-ww-live.akamaized.net/pool_74208725/live/ww/bbc_radio_two/bbc_radio_two.isml/bbc_radio_two-audio=96000.norewind.m3u8", true),
		new("BBC Radio 3", "UK", "https://as-hls-ww-live.akamaized.net/pool_23461179/live/ww/bbc_radio_three/bbc_radio_three.isml/bbc_radio_three-audio=96000.norewind.m3u8", true),
		new("Classic FM", "UK", "https://media-ssl.musicradio.com/ClassicFMMP3", true),
		new("Radio X", "UK", "https://media-ssl.musicradio.com/RadioXUKMP3", true),
		new("NTS Radio 1", "UK", "https://stream-relay-geo.ntslive.net/stream?client=direct", true),
		new("NTS Radio 2", "UK", "https://stream-relay-geo.ntslive.net/stream2?client=direct", true),

		// Germany
		new("Deutschlandfunk", "DE", "https://st01.sslstream.dlf.de/dlf/01/128/mp3/stream.mp3", true),
		new("Deutschlandfunk Nova", "DE", "https://st03.sslstream.dlf.de/dlf/03/128/mp3/stream.mp3", true),
		new("1LIVE", "DE", "https://wdr-1live-live.icecastssl.wdr.de/wdr/1live/live/mp3/128/stream.mp3", true),
		new("SWR3", "DE", "https://liveradio.swr.de/sw282p3/swr3/play.mp3", true),
		new("FluxFM", "DE", "https://streams.fluxfm.de/live/mp3-128/audio/", true),
		new("ByteFM", "DE", "https://www.byte.fm/live/mp3-128/", true),

		// US & Canada
		new("NPR (WNYC 93.9 FM)", "US", "https://fm939.wnyc.org/wnycfm", true),
		new("KEXP 90.3 FM", "US", "https://kexp.streamguys1.com/kexp160.aac", true),
		new("KCRW Eclectic 24", "US", "https://streams.kcrw.com/e24_mp3", true),
		new("Radio Paradise", "US", "https://stream.radioparadise.com/aac-128", true),
		new("CBC Music", "CA", "https://cbcradiolive.akamaized.net/hls/live/2041057/ES_R2ETR/master.m3u8", true),
		new("CKUA", "CA", "https://ckua.streamon.fm/CKUA-64k-m.mp3", true),

		// Australia & New Zealand
		new("Triple J (ABC)", "AU", "https://abc.streamguys1.com/live/triplejnsw/icecast.audio", true),
		new("Double J (ABC)", "AU", "https://abc.streamguys1.com/live/doublejnsw/icecast.audio", true),
		new("RNZ National", "NZ", "https://radionz-ice.streamguys.com/national.mp3", true),

		// Wider Europe
		new("FIP", "FR", "https://icecast.radiofrance.fr/fip-midfi.mp3", true),
		new("NPO 3FM", "NL", "https://icecast.omroep.nl/3fm-bb-mp3", true),
		new("NRK P3", "NO", "https://lyd.nrk.no/nrk_radio_p3_mp3_h", true),
		new("Sveriges Radio P3", "SE", "https://live1.sr.se/p3-aac-128", true),
		new("Radio Swiss Jazz", "CH", "https://stream.srg-ssr.ch/srgssr/rsj/mp3/128", true),
		new("Radio Swiss Classic", "CH", "https://stream.srg-ssr.ch/srgssr/rsc_de/mp3/128", true),
		new("Radio Swiss Pop", "CH", "https://stream.srg-ssr.ch/srgssr/rsp/mp3/128", true),
		new("Studio Brussel", "BE", "https://icecast.vrtcdn.be/stubru-high.mp3", true),

		// SomaFM
		new("Space Station Soma", "SPACE", "https://ice1.somafm.com/spacestation-128-aac", true),
		new("Deep Space One", "SPACE", "https://ice1.somafm.com/deepspaceone-128-aac", true),
		new("Drone Zone", "AMBIENT", "https://ice1.somafm.com/dronezone-128-aac", true),
		new("DEF CON Radio", "SYNTH", "https://ice1.somafm.com/defcon-128-aac", true),

		// Nightride FM
		new("Nightride FM", "SYNTH", "https://stream.nightride.fm/nightride.mp3", true),
		new("Chillsynth FM", "CHILL", "https://stream.nightride.fm/chillsynth.mp3", true),
		new("Datawave FM", "SYNTH", "https://stream.nightride.fm/datawave.mp3", true),
		new("Spacesynth FM", "SPACE", "https://stream.nightride.fm/spacesynth.mp3", true),
		new("Darksynth", "SYNTH", "https://stream.nightride.fm/darksynth.mp3", true),
		new("EBSM", "SYNTH", "https://stream.nightride.fm/ebsm.mp3", true),

		// Demoscene
		new("Nectarine Demoscene Radio", "DEMO", "https://stream.rcast.net/233627", true)
	};
}
