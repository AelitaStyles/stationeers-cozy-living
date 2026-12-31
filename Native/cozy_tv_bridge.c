// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT
//
// Thin C bridge dynamically linked against LGPL-2.1+ FFmpeg shared libraries
// (avformat, avcodec, avutil, swscale, swresample) so managed C# code can decode
// live HTTP/HTTPS video+audio streams without brittle C# struct-layout bindings.

#include <limits.h>
#include <math.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <stdio.h>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#define COZY_EXPORT __declspec(dllexport)
typedef volatile LONG cozy_atomic_t;
static inline int cozy_atomic_load(cozy_atomic_t* p) {
	return InterlockedCompareExchange(p, 0, 0) != 0 ? 1 : 0;
}
static inline void cozy_atomic_set(cozy_atomic_t* p, LONG v) {
	InterlockedExchange(p, v);
}
static inline int cozy_atomic_exchange(cozy_atomic_t* p, LONG v) {
	return InterlockedExchange(p, v) != 0 ? 1 : 0;
}
#else
#include <stdatomic.h>
#define COZY_EXPORT __attribute__((visibility("default")))
typedef _Atomic int cozy_atomic_t;
static inline int cozy_atomic_load(cozy_atomic_t* p) {
	return atomic_load(p) != 0 ? 1 : 0;
}
static inline void cozy_atomic_set(cozy_atomic_t* p, int v) {
	atomic_store(p, v);
}
static inline int cozy_atomic_exchange(cozy_atomic_t* p, int v) {
	return atomic_exchange(p, v) != 0 ? 1 : 0;
}
#endif

#include <libavformat/avformat.h>
#include <libavcodec/avcodec.h>
#include <libavutil/avutil.h>
#include <libavutil/channel_layout.h>
#include <libavutil/error.h>
#include <libavutil/imgutils.h>
#include <libavutil/log.h>
#include <libavutil/opt.h>
#include <libswscale/swscale.h>
#include <libswresample/swresample.h>

#define COZY_MAX_VIDEO_DIM 4096
#define COZY_MAX_AUDIO_CHANNELS 64
#define COZY_MIN_AUDIO_RATE 8000
#define COZY_MAX_AUDIO_RATE 192000
#define COZY_MAX_CODEC_ERRORS 64
#define COZY_MAX_EAGAIN_RETRIES 8

static cozy_atomic_t g_log_level_initialized = 0;

typedef struct CozyTvContext {
	cozy_atomic_t abort_flag;
	AVFormatContext* fmt_ctx;
	AVCodecContext* video_ctx;
	AVCodecContext* audio_ctx;
	struct SwsContext* sws_ctx;
	struct SwrContext* swr_ctx;
	AVChannelLayout swr_in_layout;
	int swr_in_fmt;
	int swr_in_rate;
	AVPacket* pkt;
	AVFrame* video_frame;
	AVFrame* audio_frame;
	int video_stream_idx;
	int audio_stream_idx;
	int out_width;
	int out_height;
	double video_fps;
	int out_audio_rate;
	int out_audio_channels;
	int video_pending;
	int audio_pending;
	int audio_frame_offset;
	int pkt_pending;
	int pkt_eagain_retries;
	int consecutive_codec_errors;
} CozyTvContext;

COZY_EXPORT void* cozy_tv_create(void);
COZY_EXPORT int cozy_tv_open_handle(
	void* handle,
	const char* url,
	int max_width,
	int max_height,
	int target_audio_rate,
	char* err_buf,
	int err_buf_len
);
COZY_EXPORT void* cozy_tv_open(
	const char* url,
	int max_width,
	int max_height,
	int target_audio_rate,
	char* err_buf,
	int err_buf_len
);
COZY_EXPORT void cozy_tv_request_abort(void* handle);
COZY_EXPORT void cozy_tv_close(void* handle);
COZY_EXPORT int cozy_tv_get_video_info(void* handle, int* out_width, int* out_height, double* out_fps);
COZY_EXPORT int cozy_tv_get_audio_info(void* handle, int* out_sample_rate, int* out_channels);
COZY_EXPORT int cozy_tv_read_step(
	void* handle,
	uint8_t* video_rgba_buf,
	int video_buf_bytes,
	int* out_got_video,
	double* out_video_pts,
	float* audio_pcm_buf,
	int audio_max_floats,
	int* out_audio_floats,
	char* err_buf,
	int err_buf_len
);

static void clear_err(char* buf, int buf_len) {
	if (buf && buf_len > 0) {
		buf[0] = '\0';
	}
}

static void write_err(char* buf, int buf_len, const char* msg) {
	if (!buf || buf_len <= 0) {
		return;
	}
	if (!msg) {
		buf[0] = '\0';
		return;
	}
	snprintf(buf, (size_t)buf_len, "%s", msg);
}

static void write_av_err(char* buf, int buf_len, const char* prefix, int errnum) {
	if (!buf || buf_len <= 0) {
		return;
	}
	char avbuf[128];
	av_strerror(errnum, avbuf, sizeof(avbuf));
	snprintf(buf, (size_t)buf_len, "%s: %s", prefix, avbuf);
}

static int ascii_starts_with_ci(const char* str, const char* prefix) {
	while (*prefix) {
		unsigned char a = (unsigned char)*str;
		unsigned char b = (unsigned char)*prefix;
		if (a >= 'A' && a <= 'Z') a = (unsigned char)(a + ('a' - 'A'));
		if (b >= 'A' && b <= 'Z') b = (unsigned char)(b + ('a' - 'A'));
		if (a != b) {
			return 0;
		}
		str++;
		prefix++;
	}
	return 1;
}

static int is_http_or_https_url(const char* url) {
	if (!url) {
		return 0;
	}
	return ascii_starts_with_ci(url, "http://") || ascii_starts_with_ci(url, "https://");
}

static int clamp_audio_rate(int rate) {
	if (rate <= 0) {
		return 44100;
	}
	if (rate < COZY_MIN_AUDIO_RATE) {
		return COZY_MIN_AUDIO_RATE;
	}
	if (rate > COZY_MAX_AUDIO_RATE) {
		return COZY_MAX_AUDIO_RATE;
	}
	return rate;
}

static int interrupt_cb(void* opaque) {
	CozyTvContext* ctx = (CozyTvContext*)opaque;
	if (!ctx) {
		return 0;
	}
	return cozy_atomic_load(&ctx->abort_flag);
}

static void reset_open_state(CozyTvContext* ctx) {
	if (!ctx) {
		return;
	}
	if (ctx->sws_ctx) {
		sws_freeContext(ctx->sws_ctx);
		ctx->sws_ctx = NULL;
	}
	if (ctx->swr_ctx) {
		swr_free(&ctx->swr_ctx);
	}
	av_channel_layout_uninit(&ctx->swr_in_layout);
	ctx->swr_in_fmt = AV_SAMPLE_FMT_NONE;
	ctx->swr_in_rate = 0;

	if (ctx->video_frame) av_frame_free(&ctx->video_frame);
	if (ctx->audio_frame) av_frame_free(&ctx->audio_frame);
	if (ctx->pkt) av_packet_free(&ctx->pkt);
	if (ctx->video_ctx) avcodec_free_context(&ctx->video_ctx);
	if (ctx->audio_ctx) avcodec_free_context(&ctx->audio_ctx);
	if (ctx->fmt_ctx) avformat_close_input(&ctx->fmt_ctx);

	ctx->video_stream_idx = -1;
	ctx->audio_stream_idx = -1;
	ctx->out_width = 0;
	ctx->out_height = 0;
	ctx->video_fps = 0.0;
	ctx->out_audio_rate = 0;
	ctx->out_audio_channels = 0;
	ctx->video_pending = 0;
	ctx->audio_pending = 0;
	ctx->audio_frame_offset = 0;
	ctx->pkt_pending = 0;
	ctx->pkt_eagain_retries = 0;
	ctx->consecutive_codec_errors = 0;
}

static void compute_scaled_dimensions(int src_w, int src_h, int max_w, int max_h, int* out_w, int* out_h) {
	if (src_w <= 0 || src_h <= 0) {
		*out_w = 0;
		*out_h = 0;
		return;
	}
	if (max_w <= 0 || max_w > COZY_MAX_VIDEO_DIM) max_w = COZY_MAX_VIDEO_DIM;
	if (max_h <= 0 || max_h > COZY_MAX_VIDEO_DIM) max_h = COZY_MAX_VIDEO_DIM;

	double scale = 1.0;
	if (src_w > max_w) {
		double sx = (double)max_w / (double)src_w;
		if (sx < scale) scale = sx;
	}
	if (src_h > max_h) {
		double sy = (double)max_h / (double)src_h;
		if (sy < scale) scale = sy;
	}
	int w = (int)(src_w * scale + 0.5);
	int h = (int)(src_h * scale + 0.5);
	// Round to even dimensions >= 2 for clean YUV->RGBA scaling.
	w = (w & ~1);
	h = (h & ~1);
	if (w < 2) w = 2;
	if (h < 2) h = 2;
	if (w > COZY_MAX_VIDEO_DIM) w = COZY_MAX_VIDEO_DIM;
	if (h > COZY_MAX_VIDEO_DIM) h = COZY_MAX_VIDEO_DIM;
	*out_w = w;
	*out_h = h;
}

static int open_codec(AVFormatContext* fmt, int stream_idx, AVCodecContext** out_ctx, char* err_buf, int err_len) {
	AVStream* st = fmt->streams[stream_idx];
	const AVCodec* dec = avcodec_find_decoder(st->codecpar->codec_id);
	if (!dec) {
		write_err(err_buf, err_len, "Unsupported codec");
		return AVERROR_DECODER_NOT_FOUND;
	}
	AVCodecContext* ctx = avcodec_alloc_context3(dec);
	if (!ctx) {
		write_err(err_buf, err_len, "Out of memory allocating codec context");
		return AVERROR(ENOMEM);
	}
	int ret = avcodec_parameters_to_context(ctx, st->codecpar);
	if (ret < 0) {
		avcodec_free_context(&ctx);
		write_av_err(err_buf, err_len, "avcodec_parameters_to_context", ret);
		return ret;
	}
	ctx->thread_count = (st->codecpar->codec_type == AVMEDIA_TYPE_VIDEO) ? 4 : 1;
	ret = avcodec_open2(ctx, dec, NULL);
	if (ret < 0) {
		avcodec_free_context(&ctx);
		write_av_err(err_buf, err_len, "avcodec_open2", ret);
		return ret;
	}
	*out_ctx = ctx;
	return 0;
}

static int ensure_swr_configured(
	CozyTvContext* ctx,
	const AVChannelLayout* in_layout_ptr,
	enum AVSampleFormat in_fmt,
	int in_rate
) {
	if (!ctx
		|| !in_layout_ptr
		|| !av_channel_layout_check(in_layout_ptr)
		|| in_layout_ptr->nb_channels <= 0
		|| in_layout_ptr->nb_channels > COZY_MAX_AUDIO_CHANNELS
		|| in_fmt == AV_SAMPLE_FMT_NONE
		|| in_rate <= 0) {
		return AVERROR(EINVAL);
	}

	if (ctx->swr_ctx
		&& ctx->swr_in_fmt == (int)in_fmt
		&& ctx->swr_in_rate == in_rate
		&& av_channel_layout_compare(&ctx->swr_in_layout, in_layout_ptr) == 0) {
		return 0;
	}

	AVChannelLayout out_layout = AV_CHANNEL_LAYOUT_STEREO;
	struct SwrContext* next_swr = NULL;
	int out_rate = clamp_audio_rate(ctx->out_audio_rate);

	int ret = swr_alloc_set_opts2(
		&next_swr,
		&out_layout,
		AV_SAMPLE_FMT_FLT,
		out_rate,
		in_layout_ptr,
		in_fmt,
		in_rate,
		0,
		NULL
	);
	if (ret < 0 || !next_swr) {
		swr_free(&next_swr);
		return ret < 0 ? ret : AVERROR(ENOMEM);
	}
	ret = swr_init(next_swr);
	if (ret < 0) {
		swr_free(&next_swr);
		return ret;
	}

	AVChannelLayout copied_in;
	memset(&copied_in, 0, sizeof(copied_in));
	ret = av_channel_layout_copy(&copied_in, in_layout_ptr);
	if (ret < 0) {
		swr_free(&next_swr);
		return ret;
	}

	swr_free(&ctx->swr_ctx);
	av_channel_layout_uninit(&ctx->swr_in_layout);
	ctx->swr_ctx = next_swr;
	ctx->swr_in_layout = copied_in;
	ctx->swr_in_fmt = (int)in_fmt;
	ctx->swr_in_rate = in_rate;
	return 0;
}

static int select_best_video_stream(AVFormatContext* fmt, int max_width, int max_height) {
	int best_above = -1;
	int64_t best_above_pixels = INT64_MAX;
	int best_below = -1;
	int64_t best_below_pixels = -1;

	for (unsigned int i = 0; i < fmt->nb_streams; i++) {
		AVStream* st = fmt->streams[i];
		if (!st || !st->codecpar || st->codecpar->codec_type != AVMEDIA_TYPE_VIDEO) {
			continue;
		}
		if (st->disposition & AV_DISPOSITION_ATTACHED_PIC) {
			continue;
		}
		if (!avcodec_find_decoder(st->codecpar->codec_id)) {
			continue;
		}
		int w = st->codecpar->width;
		int h = st->codecpar->height;
		if (w <= 0 || h <= 0) {
			continue;
		}
		int64_t pixels = (int64_t)w * (int64_t)h;
		int meets_target = (max_height <= 0 || h >= max_height) && (max_width <= 0 || w >= max_width);
		if (meets_target) {
			if (pixels < best_above_pixels) {
				best_above_pixels = pixels;
				best_above = (int)i;
			}
		} else if (pixels > best_below_pixels) {
			best_below_pixels = pixels;
			best_below = (int)i;
		}
	}

	if (best_above >= 0) {
		return best_above;
	}
	if (best_below >= 0) {
		return best_below;
	}
	return av_find_best_stream(fmt, AVMEDIA_TYPE_VIDEO, -1, -1, NULL, 0);
}

static void discard_unused_streams(CozyTvContext* ctx) {
	if (!ctx || !ctx->fmt_ctx) {
		return;
	}
	for (unsigned int i = 0; i < ctx->fmt_ctx->nb_streams; i++) {
		int idx = (int)i;
		if (idx != ctx->video_stream_idx && idx != ctx->audio_stream_idx) {
			ctx->fmt_ctx->streams[i]->discard = AVDISCARD_ALL;
		}
	}
}

COZY_EXPORT void* cozy_tv_create(void) {
	if (!cozy_atomic_exchange(&g_log_level_initialized, 1)) {
		av_log_set_level(AV_LOG_QUIET);
	}
	CozyTvContext* ctx = (CozyTvContext*)calloc(1, sizeof(CozyTvContext));
	if (!ctx) {
		return NULL;
	}
	ctx->video_stream_idx = -1;
	ctx->audio_stream_idx = -1;
	ctx->swr_in_fmt = AV_SAMPLE_FMT_NONE;
	return ctx;
}

COZY_EXPORT void cozy_tv_close(void* handle) {
	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (!ctx) {
		return;
	}
	reset_open_state(ctx);
	free(ctx);
}

COZY_EXPORT void cozy_tv_request_abort(void* handle) {
	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (ctx) {
		cozy_atomic_set(&ctx->abort_flag, 1);
	}
}

COZY_EXPORT int cozy_tv_open_handle(
	void* handle,
	const char* url,
	int max_width,
	int max_height,
	int target_audio_rate,
	char* err_buf,
	int err_buf_len
) {
	clear_err(err_buf, err_buf_len);

	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (!ctx) {
		write_err(err_buf, err_buf_len, "Invalid context");
		return 0;
	}
	if (!url || !url[0]) {
		write_err(err_buf, err_buf_len, "Empty stream URL");
		return 0;
	}
	if (!is_http_or_https_url(url)) {
		write_err(err_buf, err_buf_len, "Only http:// and https:// stream URLs are permitted");
		return 0;
	}
	if (interrupt_cb(ctx)) {
		write_err(err_buf, err_buf_len, "Aborted");
		return 0;
	}

	reset_open_state(ctx);

	ctx->fmt_ctx = avformat_alloc_context();
	if (!ctx->fmt_ctx) {
		write_err(err_buf, err_buf_len, "Failed to allocate format context");
		return 0;
	}
	ctx->fmt_ctx->interrupt_callback.callback = interrupt_cb;
	ctx->fmt_ctx->interrupt_callback.opaque = ctx;

	AVDictionary* opts = NULL;
	if (av_dict_set(&opts, "protocol_whitelist", "http,https,tls,tcp,crypto,httpproxy,data", 0) < 0) {
		av_dict_free(&opts);
		write_err(err_buf, err_buf_len, "Out of memory setting protocol whitelist");
		reset_open_state(ctx);
		return 0;
	}
	av_dict_set(&opts, "reconnect", "1", 0);
	av_dict_set(&opts, "reconnect_streamed", "1", 0);
	av_dict_set(&opts, "reconnect_delay_max", "5", 0);
	av_dict_set(&opts, "rw_timeout", "10000000", 0);
	av_dict_set(&opts, "http_persistent", "1", 0);
	av_dict_set(&opts, "multiple_requests", "1", 0);
	av_dict_set(&opts, "icy", "1", 0);
	av_dict_set(&opts, "user_agent", "CozyLiving/1.0", 0);

	int ret = avformat_open_input(&ctx->fmt_ctx, url, NULL, &opts);
	av_dict_free(&opts);
	if (ret < 0) {
		write_av_err(err_buf, err_buf_len, "avformat_open_input", ret);
		reset_open_state(ctx);
		return 0;
	}

	ret = avformat_find_stream_info(ctx->fmt_ctx, NULL);
	if (ret < 0) {
		write_av_err(err_buf, err_buf_len, "avformat_find_stream_info", ret);
		reset_open_state(ctx);
		return 0;
	}

	int want_video = (max_width > 0 && max_height > 0);
	if (want_video) {
		if (max_width > COZY_MAX_VIDEO_DIM) max_width = COZY_MAX_VIDEO_DIM;
		if (max_height > COZY_MAX_VIDEO_DIM) max_height = COZY_MAX_VIDEO_DIM;

		ctx->video_stream_idx = select_best_video_stream(ctx->fmt_ctx, max_width, max_height);
		if (ctx->video_stream_idx < 0) {
			write_err(err_buf, err_buf_len, "No video stream found");
			reset_open_state(ctx);
			return 0;
		}

		ret = open_codec(ctx->fmt_ctx, ctx->video_stream_idx, &ctx->video_ctx, err_buf, err_buf_len);
		if (ret < 0) {
			reset_open_state(ctx);
			return 0;
		}

		compute_scaled_dimensions(
			ctx->video_ctx->width,
			ctx->video_ctx->height,
			max_width,
			max_height,
			&ctx->out_width,
			&ctx->out_height
		);
		if (ctx->out_width <= 0 || ctx->out_height <= 0) {
			write_err(err_buf, err_buf_len, "Invalid video dimensions");
			reset_open_state(ctx);
			return 0;
		}

		AVStream* vstream = ctx->fmt_ctx->streams[ctx->video_stream_idx];
		AVRational fr = av_guess_frame_rate(ctx->fmt_ctx, vstream, NULL);
		ctx->video_fps = (fr.num > 0 && fr.den > 0) ? av_q2d(fr) : 25.0;
		if (!isfinite(ctx->video_fps) || ctx->video_fps < 1.0 || ctx->video_fps > 120.0) {
			ctx->video_fps = 25.0;
		}
	}

	ctx->audio_stream_idx = av_find_best_stream(ctx->fmt_ctx, AVMEDIA_TYPE_AUDIO, -1, ctx->video_stream_idx, NULL, 0);
	if (ctx->audio_stream_idx >= 0) {
		char aerr[128];
		aerr[0] = '\0';
		if (open_codec(ctx->fmt_ctx, ctx->audio_stream_idx, &ctx->audio_ctx, aerr, (int)sizeof(aerr)) == 0) {
			ctx->out_audio_rate = clamp_audio_rate(target_audio_rate);
			ctx->out_audio_channels = 2;
			// Eagerly initialise resampler when codec parameters are valid; drain_audio also
			// lazily configures or reconfigures it if HE-AAC / HLS ad splices change format.
			if (ctx->audio_ctx->sample_fmt != AV_SAMPLE_FMT_NONE
				&& av_channel_layout_check(&ctx->audio_ctx->ch_layout)) {
				int in_rate = ctx->audio_ctx->sample_rate > 0 ? ctx->audio_ctx->sample_rate : ctx->out_audio_rate;
				ensure_swr_configured(ctx, &ctx->audio_ctx->ch_layout, ctx->audio_ctx->sample_fmt, in_rate);
			}
		} else {
			if (!want_video) {
				write_err(err_buf, err_buf_len, aerr);
			}
			ctx->audio_stream_idx = -1;
		}
	}

	if (!want_video && ctx->audio_stream_idx < 0) {
		if (err_buf && err_buf_len > 0 && err_buf[0] == '\0') {
			write_err(err_buf, err_buf_len, "No audio stream found");
		}
		reset_open_state(ctx);
		return 0;
	}

	// Mark all unselected HLS/container variants as discarded so libavformat does not
	// download or demux unused bitrate renditions in the background.
	discard_unused_streams(ctx);

	ctx->pkt = av_packet_alloc();
	ctx->video_frame = av_frame_alloc();
	ctx->audio_frame = av_frame_alloc();
	if (!ctx->pkt || !ctx->video_frame || !ctx->audio_frame) {
		write_err(err_buf, err_buf_len, "Out of memory allocating packet/frames");
		reset_open_state(ctx);
		return 0;
	}

	return 1;
}

COZY_EXPORT void* cozy_tv_open(
	const char* url,
	int max_width,
	int max_height,
	int target_audio_rate,
	char* err_buf,
	int err_buf_len
) {
	void* ctx = cozy_tv_create();
	if (!ctx) {
		write_err(err_buf, err_buf_len, "Out of memory");
		return NULL;
	}
	if (!cozy_tv_open_handle(ctx, url, max_width, max_height, target_audio_rate, err_buf, err_buf_len)) {
		cozy_tv_close(ctx);
		return NULL;
	}
	return ctx;
}

COZY_EXPORT int cozy_tv_get_video_info(void* handle, int* out_width, int* out_height, double* out_fps) {
	if (out_width) *out_width = 0;
	if (out_height) *out_height = 0;
	if (out_fps) *out_fps = 0.0;
	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (!ctx) return 0;
	if (out_width) *out_width = ctx->out_width;
	if (out_height) *out_height = ctx->out_height;
	if (out_fps) *out_fps = ctx->video_fps;
	return 1;
}

COZY_EXPORT int cozy_tv_get_audio_info(void* handle, int* out_sample_rate, int* out_channels) {
	if (out_sample_rate) *out_sample_rate = 0;
	if (out_channels) *out_channels = 0;
	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (!ctx) return 0;
	if (out_sample_rate) *out_sample_rate = ctx->out_audio_rate;
	if (out_channels) *out_channels = ctx->out_audio_channels;
	return ctx->out_audio_channels > 0 ? 1 : 0;
}

static int drain_video(
	CozyTvContext* ctx,
	uint8_t* video_rgba_buf,
	int video_buf_bytes,
	int* out_got_video,
	double* out_video_pts
) {
	if (!ctx->video_ctx) {
		ctx->video_pending = 0;
		return 0;
	}

	int ret = avcodec_receive_frame(ctx->video_ctx, ctx->video_frame);
	if (ret == AVERROR(EAGAIN) || ret == AVERROR_EOF) {
		ctx->video_pending = 0;
		return 0;
	}
	if (ret < 0) {
		ctx->video_pending = 0;
		return ret;
	}

	int64_t needed = (int64_t)ctx->out_width * (int64_t)ctx->out_height * 4;
	if (video_rgba_buf) {
		if (needed > 0
			&& needed <= INT32_MAX
			&& (int64_t)video_buf_bytes >= needed
			&& ctx->video_frame->width > 0
			&& ctx->video_frame->height > 0
			&& ctx->video_frame->format != AV_PIX_FMT_NONE
			&& ctx->video_frame->data[0] != NULL) {
			ctx->sws_ctx = sws_getCachedContext(
				ctx->sws_ctx,
				ctx->video_frame->width,
				ctx->video_frame->height,
				(enum AVPixelFormat)ctx->video_frame->format,
				ctx->out_width,
				ctx->out_height,
				AV_PIX_FMT_RGBA,
				SWS_FAST_BILINEAR,
				NULL,
				NULL,
				NULL
			);
			if (ctx->sws_ctx) {
				uint8_t* dst_data[4] = { video_rgba_buf, NULL, NULL, NULL };
				int dst_linesize[4] = { ctx->out_width * 4, 0, 0, 0 };
				sws_scale(
					ctx->sws_ctx,
					(const uint8_t* const*)ctx->video_frame->data,
					ctx->video_frame->linesize,
					0,
					ctx->video_frame->height,
					dst_data,
					dst_linesize
				);
				if (out_got_video) *out_got_video = 1;
			}
		}
	} else if (out_got_video) {
		// Caller explicitly passed NULL video_rgba_buf to skip scaling on a catch-up frame.
		*out_got_video = 1;
	}

	if (out_video_pts) {
		int64_t ts = ctx->video_frame->best_effort_timestamp;
		AVStream* vs = ctx->fmt_ctx->streams[ctx->video_stream_idx];
		if (ts != AV_NOPTS_VALUE && vs->time_base.num > 0 && vs->time_base.den > 0) {
			double pts = (double)ts * av_q2d(vs->time_base);
			*out_video_pts = isfinite(pts) ? pts : -1.0;
		} else {
			*out_video_pts = -1.0;
		}
	}

	av_frame_unref(ctx->video_frame);
	return 1;
}

static int validate_audio_frame_planes(const AVFrame* frame, enum AVSampleFormat fmt, int channels) {
	if (!frame || !frame->extended_data || channels <= 0 || channels > COZY_MAX_AUDIO_CHANNELS) {
		return 0;
	}
	if (av_sample_fmt_is_planar(fmt)) {
		for (int c = 0; c < channels; c++) {
			if (!frame->extended_data[c]) {
				return 0;
			}
		}
		return 1;
	}
	return frame->extended_data[0] != NULL;
}

static int choose_audio_chunk(struct SwrContext* swr, int rem_samples, int max_out_samples, int in_rate, int out_rate) {
	int est = swr_get_out_samples(swr, rem_samples);
	if (est >= 0 && est <= max_out_samples) {
		return rem_samples;
	}
	int64_t delay = swr_get_delay(swr, out_rate);
	if (delay > (int64_t)max_out_samples * 2) {
		return 0;
	}
	int64_t scaled = ((int64_t)max_out_samples * (int64_t)in_rate) / (int64_t)out_rate;
	int chunk = scaled > (int64_t)rem_samples ? rem_samples : (int)scaled;
	if (chunk < 1) {
		chunk = 1;
	}
	return chunk;
}

static int drain_audio(
	CozyTvContext* ctx,
	float* audio_pcm_buf,
	int audio_max_floats,
	int* out_audio_floats
) {
	if (!ctx->audio_ctx) {
		ctx->audio_pending = 0;
		ctx->audio_frame_offset = 0;
		return 0;
	}

	if (ctx->audio_frame_offset == 0) {
		int ret = avcodec_receive_frame(ctx->audio_ctx, ctx->audio_frame);
		if (ret == AVERROR(EAGAIN) || ret == AVERROR_EOF) {
			ctx->audio_pending = 0;
			return 0;
		}
		if (ret < 0) {
			ctx->audio_pending = 0;
			return ret;
		}
	}

	if (!audio_pcm_buf || audio_max_floats < 2 || ctx->audio_frame->nb_samples <= ctx->audio_frame_offset) {
		av_frame_unref(ctx->audio_frame);
		ctx->audio_frame_offset = 0;
		return 1;
	}

	enum AVSampleFormat frame_fmt = (enum AVSampleFormat)ctx->audio_frame->format;
	int bps = av_get_bytes_per_sample(frame_fmt);
	const AVChannelLayout* layout = NULL;
	if (av_channel_layout_check(&ctx->audio_frame->ch_layout)) {
		layout = &ctx->audio_frame->ch_layout;
	} else if (av_channel_layout_check(&ctx->audio_ctx->ch_layout)) {
		layout = &ctx->audio_ctx->ch_layout;
	}

	if (!layout
		|| bps <= 0
		|| !validate_audio_frame_planes(ctx->audio_frame, frame_fmt, layout->nb_channels)) {
		av_frame_unref(ctx->audio_frame);
		ctx->audio_frame_offset = 0;
		return 1;
	}

	int frame_rate = ctx->audio_frame->sample_rate > 0
		? ctx->audio_frame->sample_rate
		: (ctx->audio_ctx->sample_rate > 0 ? ctx->audio_ctx->sample_rate : ctx->out_audio_rate);

	int swr_err = ensure_swr_configured(ctx, layout, frame_fmt, frame_rate);
	if (swr_err < 0) {
		av_frame_unref(ctx->audio_frame);
		ctx->audio_frame_offset = 0;
		return swr_err;
	}

	int channels = layout->nb_channels;
	int planar = av_sample_fmt_is_planar(frame_fmt);
	int rem = ctx->audio_frame->nb_samples - ctx->audio_frame_offset;
	int max_samples = audio_max_floats / 2;
	int chunk = choose_audio_chunk(ctx->swr_ctx, rem, max_samples, frame_rate, ctx->out_audio_rate);

	const uint8_t* chunk_planes[COZY_MAX_AUDIO_CHANNELS];
	if (planar) {
		size_t byte_off = (size_t)ctx->audio_frame_offset * (size_t)bps;
		for (int c = 0; c < channels; c++) {
			chunk_planes[c] = ctx->audio_frame->extended_data[c] + byte_off;
		}
	} else {
		size_t byte_off = (size_t)ctx->audio_frame_offset * (size_t)bps * (size_t)channels;
		chunk_planes[0] = ctx->audio_frame->extended_data[0] + byte_off;
	}

	uint8_t* out_planes[1] = { (uint8_t*)audio_pcm_buf };
	int converted = swr_convert(ctx->swr_ctx, out_planes, max_samples, chunk_planes, chunk);
	if (converted == 0 && chunk == 0) {
		// Resampler had no drainable samples without more input; feed 1 sample to guarantee progress.
		chunk = 1;
		converted = swr_convert(ctx->swr_ctx, out_planes, max_samples, chunk_planes, chunk);
	}
	if (converted < 0) {
		av_frame_unref(ctx->audio_frame);
		ctx->audio_frame_offset = 0;
		return converted;
	}
	if (converted > 0 && out_audio_floats) {
		*out_audio_floats = converted * 2;
	}

	ctx->audio_frame_offset += chunk;
	if (ctx->audio_frame_offset >= ctx->audio_frame->nb_samples) {
		av_frame_unref(ctx->audio_frame);
		ctx->audio_frame_offset = 0;
	} else {
		ctx->audio_pending = 1;
	}
	return 1;
}

static int is_fatal_codec_error(int errnum) {
	return errnum == AVERROR(ENOMEM) || errnum == AVERROR(EINVAL);
}

static int send_current_packet(CozyTvContext* ctx, AVCodecContext* codec, int* pending_flag, char* err_buf, int err_buf_len) {
	int ret = avcodec_send_packet(codec, ctx->pkt);
	if (ret == AVERROR(EAGAIN)) {
		if (++ctx->pkt_eagain_retries >= COZY_MAX_EAGAIN_RETRIES) {
			av_packet_unref(ctx->pkt);
			ctx->pkt_pending = 0;
			ctx->pkt_eagain_retries = 0;
			if (++ctx->consecutive_codec_errors >= COZY_MAX_CODEC_ERRORS) {
				write_av_err(err_buf, err_buf_len, "avcodec_send_packet", ret);
				return -1;
			}
			return 0;
		}
		// Decoder queue is full: keep ctx->pkt_pending = 1 and drain on the next iteration.
		*pending_flag = 1;
		return 0;
	}
	av_packet_unref(ctx->pkt);
	ctx->pkt_pending = 0;
	ctx->pkt_eagain_retries = 0;
	if (ret == 0) {
		*pending_flag = 1;
		ctx->consecutive_codec_errors = 0;
		return 1;
	}
	if (is_fatal_codec_error(ret) || ++ctx->consecutive_codec_errors >= COZY_MAX_CODEC_ERRORS) {
		write_av_err(err_buf, err_buf_len, "avcodec_send_packet", ret);
		return -1;
	}
	return 0;
}

COZY_EXPORT int cozy_tv_read_step(
	void* handle,
	uint8_t* video_rgba_buf,
	int video_buf_bytes,
	int* out_got_video,
	double* out_video_pts,
	float* audio_pcm_buf,
	int audio_max_floats,
	int* out_audio_floats,
	char* err_buf,
	int err_buf_len
) {
	if (out_got_video) *out_got_video = 0;
	if (out_video_pts) *out_video_pts = -1.0;
	if (out_audio_floats) *out_audio_floats = 0;
	clear_err(err_buf, err_buf_len);

	CozyTvContext* ctx = (CozyTvContext*)handle;
	if (!ctx || !ctx->fmt_ctx) {
		write_err(err_buf, err_buf_len, "Invalid context");
		return -1;
	}

	for (int iter = 0; iter < 64; iter++) {
		if (interrupt_cb(ctx)) {
			return 0;
		}
		if (ctx->video_pending) {
			int r = drain_video(ctx, video_rgba_buf, video_buf_bytes, out_got_video, out_video_pts);
			if (r > 0) {
				ctx->consecutive_codec_errors = 0;
				ctx->pkt_eagain_retries = 0;
				return 1;
			}
			if (r < 0 && (is_fatal_codec_error(r) || ++ctx->consecutive_codec_errors >= COZY_MAX_CODEC_ERRORS)) {
				write_av_err(err_buf, err_buf_len, "avcodec_receive_frame(video)", r);
				return -1;
			}
		}
		if (ctx->audio_pending || ctx->audio_frame_offset > 0) {
			int r = drain_audio(ctx, audio_pcm_buf, audio_max_floats, out_audio_floats);
			if (r > 0) {
				ctx->consecutive_codec_errors = 0;
				ctx->pkt_eagain_retries = 0;
				return 1;
			}
			if (r < 0 && (is_fatal_codec_error(r) || ++ctx->consecutive_codec_errors >= COZY_MAX_CODEC_ERRORS)) {
				write_av_err(err_buf, err_buf_len, "avcodec_receive_frame(audio)", r);
				return -1;
			}
		}

		if (!ctx->pkt_pending) {
			int ret = av_read_frame(ctx->fmt_ctx, ctx->pkt);
			if (ret < 0) {
				if (ret == AVERROR_EOF || interrupt_cb(ctx)) {
					return 0;
				}
				write_av_err(err_buf, err_buf_len, "av_read_frame", ret);
				return -1;
			}
			ctx->pkt_pending = 1;
			ctx->pkt_eagain_retries = 0;
		}

		if (ctx->video_ctx && ctx->pkt->stream_index == ctx->video_stream_idx) {
			if (send_current_packet(ctx, ctx->video_ctx, &ctx->video_pending, err_buf, err_buf_len) < 0) {
				return -1;
			}
			continue;
		}

		if (ctx->audio_ctx && ctx->pkt->stream_index == ctx->audio_stream_idx) {
			if (send_current_packet(ctx, ctx->audio_ctx, &ctx->audio_pending, err_buf, err_buf_len) < 0) {
				return -1;
			}
			continue;
		}

		av_packet_unref(ctx->pkt);
		ctx->pkt_pending = 0;
		ctx->pkt_eagain_retries = 0;
	}

	return 1;
}
