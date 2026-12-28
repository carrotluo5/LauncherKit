export interface FormatBytesOptions {
  /** Fixed decimals for KB+, or 'adaptive' for 0/1/2 decimals by magnitude. Defaults to 1. */
  precision?: number | 'adaptive';
}

export function formatBytes(bytes: number, options?: FormatBytesOptions): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  let val = bytes;
  let idx = 0;
  while (val >= 1024 && idx < units.length - 1) {
    val /= 1024;
    idx++;
  }
  if (idx === 0) return `${Math.round(val)} ${units[idx]}`;
  const precision = options?.precision ?? 1;
  if (precision === 'adaptive') {
    const decimals = val >= 100 ? 0 : val >= 10 ? 1 : 2;
    return `${val.toFixed(decimals)} ${units[idx]}`;
  }
  return `${val.toFixed(precision)} ${units[idx]}`;
}

export function formatSpeed(bytesPerSec: number): string {
  if (!Number.isFinite(bytesPerSec) || bytesPerSec <= 0) return '0 MB/s';
  return `${(bytesPerSec / (1024 * 1024)).toFixed(1)} MB/s`;
}

export function getChannelShortTag(channel: string): string {
  switch (channel) {
    case 'Official':
      return '官';
    case 'Bilibili':
      return 'B';
    case 'Global':
      return '国际';
    case 'GooglePlay':
      return 'GP';
    case 'Steam':
      return 'Steam';
    default:
      return channel.slice(0, 3);
  }
}

export function formatChannelName(channel: string): string {
  switch ((channel || '').toLowerCase()) {
    case 'mobile':
      return '官服手机';
    case 'bilibili':
      return 'B站账号';
    case 'email':
      return '邮箱账号';
    case 'google':
      return 'Google';
    case 'apple':
      return 'Apple';
    default:
      return channel || '未知渠道';
  }
}

export function formatDuration(seconds: number): string {
  if (!Number.isFinite(seconds) || seconds <= 0) return '0 分钟';
  const hours = seconds / 3600;
  if (hours >= 1) return `${hours.toFixed(1)} 小时`;
  return `${Math.max(1, Math.round(seconds / 60))} 分钟`;
}

export function formatUnixSeconds(sec: number): string {
  if (!Number.isFinite(sec) || sec <= 0) return '未知';
  const d = new Date(sec * 1000);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function formatUnixMsDate(ms: number): string {
  if (!Number.isFinite(ms) || ms <= 0) return '未知';
  const d = new Date(ms);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

export function formatShortHash(hash: string): string {
  if (!hash) return '';
  return hash.slice(0, 8);
}

export function sumPlaytimeHours(seconds: number): string {
  if (!Number.isFinite(seconds) || seconds <= 0) return '0.0';
  return (seconds / 3600).toFixed(1);
}
