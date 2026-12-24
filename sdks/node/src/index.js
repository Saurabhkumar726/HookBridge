import { createHmac, timingSafeEqual } from 'node:crypto';

export class HookBridgeClient {
  constructor({ apiKey, baseUrl = 'https://api.hookbridge.com' }) {
    if (!apiKey) throw new TypeError('apiKey is required');
    this.apiKey = apiKey;
    this.baseUrl = baseUrl.replace(/\/$/, '');
  }

  async sendEvent(type, data, { idempotencyKey = crypto.randomUUID(), environment = 'production', fetchImpl = fetch } = {}) {
    if (!type || typeof type !== 'string') throw new TypeError('type must be a non-empty string');
    const response = await fetchImpl(`${this.baseUrl}/api/v1/events`, {
      method: 'POST',
      headers: { 'content-type': 'application/json', 'x-api-key': this.apiKey, 'idempotency-key': idempotencyKey },
      body: JSON.stringify({ type, data, environment })
    });
    if (!response.ok) throw new Error(`HookBridge returned HTTP ${response.status}: ${(await response.text()).slice(0, 2000)}`);
    return response.json();
  }
}

export function verifyWebhookSignature(rawBody, header, secret, toleranceSeconds = 300, nowSeconds = Math.floor(Date.now() / 1000)) {
  if (typeof header !== 'string' || !secret) return false;
  const fields = Object.fromEntries(header.split(',').map(part => part.split('=', 2)));
  const timestamp = Number(fields.t);
  if (!Number.isInteger(timestamp) || Math.abs(nowSeconds - timestamp) > toleranceSeconds || !/^[a-f0-9]{64}$/i.test(fields.v1 ?? '')) return false;
  const digest = createHmac('sha256', secret).update(`${timestamp}.${rawBody}`).digest();
  const supplied = Buffer.from(fields.v1, 'hex');
  return supplied.length === digest.length && timingSafeEqual(supplied, digest);
}
