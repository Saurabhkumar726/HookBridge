import test from 'node:test';
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { HookBridgeClient, verifyWebhookSignature } from '../src/index.js';

test('verifies a fresh HookBridge HMAC and rejects invalid or stale signatures', () => {
  const body = '{"type":"invoice.paid"}'; const secret = 'whsec_test'; const timestamp = 1_800_000_000;
  const signature = createHmac('sha256', secret).update(`${timestamp}.${body}`).digest('hex');
  assert.equal(verifyWebhookSignature(body, `t=${timestamp},v1=${signature}`, secret, 300, timestamp), true);
  assert.equal(verifyWebhookSignature(`${body} `, `t=${timestamp},v1=${signature}`, secret, 300, timestamp), false);
  assert.equal(verifyWebhookSignature(body, `t=${timestamp - 500},v1=${signature}`, secret, 300, timestamp), false);
});

test('sends event with API key and idempotency headers', async () => {
  let captured;
  const client = new HookBridgeClient({ apiKey: 'hb_live_test', baseUrl: 'http://localhost:5080/' });
  const result = await client.sendEvent('invoice.paid', { id: 'inv_1' }, { idempotencyKey: 'req-1', fetchImpl: async (url, options) => { captured = { url, options }; return { ok: true, json: async () => ({ eventId: 'evt_1', duplicate: false }) }; } });
  assert.equal(captured.url, 'http://localhost:5080/api/v1/events');
  assert.equal(captured.options.headers['x-api-key'], 'hb_live_test');
  assert.equal(captured.options.headers['idempotency-key'], 'req-1');
  assert.deepEqual(result, { eventId: 'evt_1', duplicate: false });
});
