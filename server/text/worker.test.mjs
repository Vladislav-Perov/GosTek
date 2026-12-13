import { test } from "node:test";
import assert from "node:assert/strict";
import worker from "./worker.js";

const env = { GROQ_API_KEY: "test-key", GENERATION_LIMIT: { limit: async () => ({ success: true }) } };

test("writing task reaches the provider with Belarusian and comment instructions", async t => {
  const message = "Умовы сустрэчы.\n\nЗадача Ліста. Правер лагічныя супярэчнасці.";
  let messages;
  mockProvider(t, { text: "Яўных супярэчнасцей няма.", question: null }, data => { messages = data.messages; });
  const response = await worker.fetch(request({ kind: "document_text", message }), env);
  assert.equal(response.status, 200);
  assert.equal(response.headers.get("X-GosTek-Provider"), "primary");
  assert.match(messages[0].content, /па-беларуску/);
  assert.match(messages[0].content, /только комментарий/);
  assert.equal(JSON.parse(messages[1].content).message, message);
});

for (const kind of ["explanation", "document_text"]) {
  test("both providers get the same task and factual constraints for " + kind, async t => {
    let primaryMessages;
    mockProvider(t, { text: "Сегодня я опоздал.", question: null }, data => {
      primaryMessages = data.messages;
    });
    const backup = { ...env, AI: { run: async (_model, options) => {
      assert.deepEqual(options.messages.slice(0, 2), primaryMessages);
      return { response: { text: "Я опоздал из-за автобуса.", question: "" } };
    } } };
    const response = await worker.fetch(request({ kind, message: "Опоздал из-за автобуса" }), backup);
    assert.equal(response.status, 200);
    assert.match(primaryMessages[0].content, kind === "explanation" ? /от первого лица/ : /для заявления/i);
    assert.deepEqual(await response.json(), { text: "Я опоздал из-за автобуса.", question: null });
  });
}

for (const result of [
  { text: "Опоздал на 25 минут.", question: null },
  { text: "Я, [ФИО_1], работаю в компании.", question: null },
  { text: "Уважаемый [EMAIL_1], прошу перенести встречу.", question: null },
  { text: null, question: "Что произошло? Где вы работаете?" },
]) {
  test("both providers reject " + (result.text ?? result.question), async t => {
    mockProvider(t, result);
    const backupOnly = { GENERATION_LIMIT: env.GENERATION_LIMIT, AI: { run: async () => ({ response: result }) } };
    for (const provider of [env, backupOnly]) {
      const response = await worker.fetch(request({
        message: "Опоздал на 15 минут. Контакт [EMAIL_1].", kind: "explanation",
      }), provider);
      assert.equal(response.status, 502);
    }
  });
}

function request(body) {
  return new Request("https://example.com/generate", { method: "POST", body: JSON.stringify(body) });
}

function mockProvider(t, result, check = () => {}) {
  return t.mock.method(globalThis, "fetch", async (_url, options) => {
    check(JSON.parse(options.body));
    return Response.json({ choices: [{ message: { content: JSON.stringify(result) } }] });
  });
}

test("returns only the generated fragment and sends only the chat revision", async t => {
  const user = { message: "Shorten it", previousText: "A longer fragment." };
  mockProvider(t, { text: "A short fragment.", question: null }, providerRequest => {
    assert.deepEqual(JSON.parse(providerRequest.messages[1].content), user);
    assert.equal(providerRequest.response_format.json_schema.strict, true);
  });
  const response = await worker.fetch(request({ ...user, kind: "document_text" }), env);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: "A short fragment.", question: null });
});

test("returns a clarification separately from a fragment", async t => {
  mockProvider(t, { text: null, question: "What happened?" });
  const response = await worker.fetch(request({ message: "Write an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: null, question: "What happened?" });
});

test("rejects document fields and profile data at the API boundary", async t => {
  const upstream = mockProvider(t, {});
  const response = await worker.fetch(request({
    message: "Draft an explanation", kind: "explanation", fields: { name: "private" },
  }), env);
  assert.equal(response.status, 400);
  assert.equal(upstream.mock.callCount(), 0);
});

test("rejects a result containing both a question and a fragment", async t => {
  mockProvider(t, { text: "Draft", question: "Question?" });
  const response = await worker.fetch(request({ message: "Draft an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 502);
});

test("rejects an oversized body without Content-Length", async () => {
  const response = await worker.fetch(request({ message: "a".repeat(65 * 1024), kind: "explanation" }), env);
  assert.equal(response.status, 413);
});

test("reports unconfigured, rate-limited and unavailable providers", async t => {
  const body = { message: "Draft an explanation", kind: "explanation" };
  assert.equal((await worker.fetch(request(body), {})).status, 503);
  const limited = { ...env, GENERATION_LIMIT: { limit: async () => ({ success: false }) } };
  assert.equal((await worker.fetch(request(body), limited)).status, 429);
  t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 503 }));
  assert.equal((await worker.fetch(request(body), env)).status, 503);
});

test("uses Workers-compatible manual redirects and rejects an upstream redirect", async t => {
  const upstream = t.mock.method(globalThis, "fetch", async (_url, options) => {
    assert.equal(options.redirect, "manual");
    return Response.redirect("https://example.com/redirect", 302);
  });
  const response = await worker.fetch(request({ message: "Draft an explanation", kind: "explanation" }), env);
  assert.equal(response.status, 503);
  assert.equal(upstream.mock.callCount(), 1);
});

test("falls back to Workers AI after Groq rejects the request", async t => {
  t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 403 }));
  const backup = { ...env, AI: { run: async (_model, options) => {
    assert.equal(options.response_format.type, "json_schema");
    return { response: { text: "I was late due to a bus breakdown.", question: null } };
  } } };
  const response = await worker.fetch(request({ message: "My bus broke down", kind: "explanation" }), backup);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { text: "I was late due to a bus breakdown.", question: null });
  assert.equal(response.headers.get("X-GosTek-Provider"), "fallback");
});

test("connection loss falls back once and reports the winning provider", async t => {
  const primary = t.mock.method(globalThis, "fetch", async () => { throw new TypeError("disconnected"); });
  const run = t.mock.fn(async () => ({ response: { text: "Встреча перенесена.", question: "" } }));
  const response = await worker.fetch(request({ message: "Перенесли встречу", kind: "document_text" }),
    { ...env, AI: { run } });
  assert.equal(response.headers.get("X-GosTek-Provider"), "fallback");
  assert.equal(primary.mock.callCount(), 1);
  assert.equal(run.mock.callCount(), 1);
});

test("backup quota stops inference and returns a waiting period", async t => {
  t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 503 }));
  const run = t.mock.fn();
  const response = await worker.fetch(request({ message: "Пример", kind: "document_text" }),
    { ...env, AI: { run }, FALLBACK_LIMIT: { limit: async () => ({ success: false }) } });
  assert.equal(response.status, 429);
  assert.equal(response.headers.get("Retry-After"), "60");
  assert.equal(run.mock.callCount(), 0);
});

test("primary timeout switches to backup and backup timeout returns 504", async t => {
  const deadlines = [];
  t.mock.method(AbortSignal, "timeout", ms => {
    deadlines.push(ms);
    const timer = new AbortController();
    setTimeout(() => timer.abort(), 5);
    return timer.signal;
  });
  t.mock.method(globalThis, "fetch", (_, { signal }) => new Promise((_, reject) =>
    signal.addEventListener("abort", () => reject(signal.reason), { once: true })));
  const run = t.mock.fn(() => new Promise(() => {}));
  const response = await worker.fetch(request({ message: "Текст", kind: "document_text" }), { ...env, AI: { run } });
  assert.equal(response.status, 504);
  assert.deepEqual(deadlines, [6000, 10000]);
  assert.equal(run.mock.callCount(), 1);
});
