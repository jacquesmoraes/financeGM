import { ApiError } from './models';

export function readApiError(err: unknown, fallback: string): string {
  if (err && typeof err === 'object' && 'error' in err) {
    const payload = (err as { error?: ApiError | string }).error;
    if (typeof payload === 'string' && payload.trim()) {
      return payload;
    }

    if (payload && typeof payload === 'object') {
      const details = payload.errors
        ? Object.values(payload.errors).flat().filter((item): item is string => Boolean(item?.trim()))
        : [];
      if (details[0]) {
        return details[0];
      }

      if (payload.message?.trim()) {
        return payload.message;
      }
    }
  }

  return fallback;
}
