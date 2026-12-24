// Read-only Instagram reader for the widget. One run = one refresh: GET calls only, one JSON line on stdout.
// The token comes in on standard input, or from the file named in local.json (a private file that is never shared). It is never stored here, logged or put in an error.
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const STATE = path.join(root, "data", "state.json");
const json = (f) => { try { return JSON.parse(fs.readFileSync(path.join(root, f), "utf8").replace(/^\uFEFF/, "")); } catch { return {}; } };
const TOKEN_FILE = json("local.json").tokenFile, set = json("data/settings.json");
const TEST = /^http:\/\/127\.0\.0\.1:\d+$/.test(process.env.AVW_TEST_API || "") ? process.env.AVW_TEST_API : "";      // tests only, this PC only
let G = "", IG = "", ME = "", insta = false;               // set in login(): nothing here belongs to one account
const BASE = Number(process.env.AVW_BASE_SEC || 15);       // normal gap between refreshes, seconds
const now = Date.now(), MIN = 60000;

const blank = () => ({ reels: [], daily: {}, media: {}, notes: [], seen: [], samples: [] });
let st = { ...blank(), ...json("data/state.json") };
const readTo = Number(set.read) || 0;                       // what the user has already seen: new likes never join a line already read

let token = "", usage = 0, regain = 0;
async function get(p) {
  const r = await fetch(G + p, { headers: { Authorization: "Bearer " + token }, signal: AbortSignal.timeout(20000) });
  for (const h of ["x-app-usage", "x-business-use-case-usage"]) {
    try {
      const v = JSON.parse(r.headers.get(h) || "{}");
      for (const o of h === "x-app-usage" ? [v] : Object.values(v).flat()) {
        usage = Math.max(usage, o.call_count || 0, o.total_cputime || 0, o.total_time || 0);
        regain = Math.max(regain, o.estimated_time_to_regain_access || 0);
      }
    } catch {}
  }
  let j;
  try { j = JSON.parse(await r.text()); } catch { throw Object.assign(new Error("HTTP " + r.status), { status: r.status }); }
  if (j.error || !r.ok) throw Object.assign(new Error("Instagram error " + (j.error?.code ?? r.status)), { status: r.status, code: j.error?.code });
  return j;
}

// Instagram counts a day from midnight to midnight, US Pacific time.
const la = (t) => new Date(t).toLocaleDateString("en-CA", { timeZone: "America/Los_Angeles" });
const dayStart = (k) => { const t = Date.parse(k + "T07:00:00Z"); return la(t) === k ? t : t + 3600000; };
const addDay = (k, n) => new Date(Date.parse(k + "T12:00:00Z") + n * 86400000).toISOString().slice(0, 10);
const num = (v, old) => (Number.isFinite(v) ? v : old);     // a missing field keeps the last real number
const title = (c) => (c || "").split("\n").map((s) => s.trim()).find(Boolean) || "Reel";

const clean = (t) => String(t || "").replace(/\s+/g, " ").trim().slice(0, 300);

function note(kind, id, n, text, who) {                     // rises of one kind on one post within 30 min become one line
  const last = st.notes.find((x) => x.kind === kind && x.id === id && now - x.first < 30 * MIN && x.ts > readTo);
  if (n && last) { last.n += n; last.ts = now; last.text = text; return; }
  st.notes.push({ kind, id, n: n || 0, text, who: who || "", ts: now, first: now });
}

const refused = (e) => [3, 10, 100, 200].includes(e.code) || (e.code > 200 && e.code < 300);   // a field or permission this token does not have

// Finds the account from the token alone and remembers it until the token changes.
async function login() {
  insta = /^IG/.test(token); G = (TEST || (insta ? "https://graph.instagram.com" : "https://graph.facebook.com")) + "/v23.0";
  const mark = TOKEN_FILE ? "file " + fs.statSync(TOKEN_FILE).mtimeMs : createHash("sha256").update(token).digest("hex").slice(0, 16);
  if (!st.acct || st.mark !== mark || (set.account && set.account !== st.acct.id)) {
    let list = [];
    if (insta) { const m = await get("/me?fields=user_id,username,profile_picture_url"); list = [{ id: String(m.user_id), name: m.username, pic: m.profile_picture_url }]; }
    else {
      const f = "instagram_business_account{id,username,profile_picture_url}";
      let e1; try { list = ((await get("/me/accounts?limit=100&fields=" + f)).data || []).map((x) => x.instagram_business_account); } catch (e) { if (!refused(e)) throw e; e1 = e; }
      if (!list.some(Boolean)) try { list = [(await get("/me?fields=" + f)).instagram_business_account]; } catch (e) { if (!refused(e)) throw e; }     // a Page token
      list = list.filter(Boolean).map((x) => ({ id: x.id, name: x.username, pic: x.profile_picture_url }));
      if (!list.length) throw Object.assign(new Error("no account"), { kind: e1 ? "permission" : "account" });
    }
    const pick = list.find((x) => x.id === set.account) || (list.length === 1 ? list[0] : null);
    if (!pick) throw Object.assign(new Error("choose"), { kind: "choose", list });
    if (st.acct && st.acct.id !== pick.id) st = blank();     // another account: never compare its numbers with the old ones
    st.acct = { id: pick.id, name: pick.name }; st.mark = mark; st.tokenAt = now; st.level = undefined;
    if (pick.pic) try {
      const r = await fetch(pick.pic, { signal: AbortSignal.timeout(8000) });
      if (r.ok && /^image/.test(r.headers.get("content-type") || "")) { fs.mkdirSync(path.join(root, "data", "thumbs"), { recursive: true }); fs.writeFileSync(path.join(root, "data", "thumbs", "me-" + pick.id + ".jpg"), Buffer.from(await r.arrayBuffer())); }
    } catch {}
  }
  IG = st.acct.id; ME = st.acct.name;
  // An Instagram-login token lives 60 days and can be renewed once it is a day old: renew every week and hand the new one to the widget, which keeps it encrypted.
  if (insta && !TOKEN_FILE && now - st.tokenAt > 7 * 86400000 && now - (st.renewTry || 0) > 86400000) {
    st.renewTry = now;
    try {
      const r = await fetch((TEST || "https://graph.instagram.com") + "/refresh_access_token?grant_type=ig_refresh_token&access_token=" + encodeURIComponent(token), { signal: AbortSignal.timeout(20000) });
      const j = await r.json();
      if (/^IG[\w-]+$/.test(j.access_token || "")) { console.log("TOKEN " + j.access_token); token = j.access_token; st.tokenAt = now; st.mark = createHash("sha256").update(token).digest("hex").slice(0, 16); }
    } catch {}
  }
}

// What one request may ask for. A token without a permission, or an Instagram-login token, gets a smaller request instead of nothing.
const COMMENTS = ",comments.limit(10){id,text,username,timestamp,replies.limit(5){id,text,username,timestamp}}";
const fields = (level) => "id,caption,timestamp,is_shared_to_feed,like_count,comments_count,thumbnail_url,media_url" + (insta ? ",media_type,permalink" : ",media_product_type")
  + (level === 0 || level === 2 ? ",reposts_count,total_views_count" : "") + (level < 2 ? COMMENTS : "");
async function first() {
  const levels = insta ? [1, 3] : [0, 1, 2, 3];
  if (now - (st.levelAt || 0) > 86400000) st.level = undefined;            // look once a day whether more is allowed now
  for (const l of levels.slice(Math.max(0, levels.indexOf(st.level)))) {
    try { const a = await get(`/${IG}?fields=followers_count,media.limit(25){${fields(l)}}`); if (st.level !== l) { st.level = l; st.levelAt = now; } return a; }
    catch (e) { if (!refused(e)) throw e; if (l === levels.at(-1)) throw Object.assign(e, { kind: "permission" }); }
  }
}

async function main() {
  st.notes = st.notes.filter((x) => x.kind !== "save");      // no notifications for saves (the count stays on the card)
  const a = await first(), F = fields(st.level), direct = st.level === 0 || st.level === 2;
  const media = a.media?.data || [];
  const good = (m) => (insta ? /\/reel\//.test(m.permalink || "") && m.is_shared_to_feed !== false : m.media_product_type === "REELS" && m.is_shared_to_feed === true);   // false = trial reel
  let after = a.media?.paging?.cursors?.after;
  for (let i = 0; i < 3 && after && media.filter(good).length < 5; i++) {
    const b = await get(`/${IG}/media?limit=25&after=${encodeURIComponent(after)}&fields=${F}`);
    media.push(...(b.data || [])); after = b.data?.length ? b.paging?.cursors?.after : null;
  }
  const firstRun = !st.ok;

  if (Number.isFinite(a.followers_count)) {
    // For a minute or more after a change Instagram's servers disagree and the answers flip between two counts. A count above the peak shows at once and is a new follower.
    // Any other change shows when 4 of the last 5 answers are on the same side of the shown count (about a minute; the most common of them, the newest if equal), or at once after a pause. The peak stays 30 minutes after a drop, so a flip back up is no new follower.
    const f = a.followers_count; st.followers ??= f; st.peak ??= st.followers;
    if (st.low && now - st.low > 30 * MIN) { st.peak = st.followers; st.low = 0; }
    st.raw = [...(st.raw || []), f].slice(-5);
    if (f > st.peak) { note("follow", "acct", f - st.peak, ""); st.followers = st.peak = f; st.low = 0; st.raw = []; }
    else {
      const side = [st.raw.filter((x) => x < st.followers), st.raw.filter((x) => x > st.followers)].find((l) => l.length >= 4) || [], times = (x) => side.filter((y) => y === x).length;
      const v = now - (st.ok || 0) > 10 * MIN ? f : side.length ? side.reduce((b, x) => (times(x) >= times(b) ? x : b)) : st.followers;
      if (v !== st.followers) { st.followers = v; st.low = v < st.peak ? now : 0; st.raw = []; }
    }
    if (!st.samples.length || now - st.samples.at(-1).t >= 10 * MIN) st.samples.push({ t: now, f: st.followers });
    st.samples = st.samples.filter((s) => now - s.t < 5 * 86400000);
  }

  const seen = new Set(st.seen), fresh = [];
  for (const m of media) {
    const old = st.media[m.id], t = title(m.caption);
    const cur = {
      views: num(m.total_views_count, old?.views), comments: num(m.comments_count, old?.comments),
      likes: num(m.like_count, old?.likes), reposts: num(m.reposts_count, old?.reposts), saves: old?.saves,
    };
    if (old && cur.likes > old.likes) note("like", m.id, cur.likes - old.likes, t);
    if (old && cur.reposts > old.reposts) note("repost", m.id, cur.reposts - old.reposts, t);
    for (const c of m.comments?.data || []) {
      const rs = c.replies?.data || [], mine = rs.filter((r) => r.username === ME).sort((x, y) => Date.parse(x.timestamp) - Date.parse(y.timestamp));
      const known = st.notes.find((x) => x.kind === "comment" && x.id === c.id);
      if (known) { known.media = m.id; if (mine.length) known.reply = clean(mine[0].text); }     // an automatic answer may come a few seconds later
      for (const x of [c, ...rs]) {
        if (seen.has(x.id) || x.username === ME) continue;
        seen.add(x.id);
        const ts = Date.parse(x.timestamp), ans = x === c ? mine[0] : mine.find((r) => Date.parse(r.timestamp) >= ts);
        fresh.push({ kind: x === c ? "comment" : "reply", id: x.id, media: m.id, n: 0, text: clean(x.text), who: x.username || "", reply: ans ? clean(ans.text) : "", ts, first: ts });
      }
    }
    st.media[m.id] = cur;
  }
  fresh.sort((x, y) => y.ts - x.ts);
  // First run: show the 10 latest comments as already read. Later: only comments written since the last good refresh.
  if (firstRun) { st.notes.push(...fresh.slice(0, 10)); st.baseline = now; }
  else st.notes.push(...fresh.filter((c) => c.ts > st.ok - 10 * MIN));
  st.seen = [...seen].slice(-3000);
  st.notes = st.notes.sort((x, y) => y.ts - x.ts).slice(0, 60);
  const list = media.filter(good).slice(0, 5);
  if (list.length) st.reels = list.map((m) => ({ id: m.id, title: title(m.caption), date: m.timestamp }));
  st.ok = now;

  // Small reel pictures for the notification list: each is fetched once, a few per run; a failure only means no picture.
  const used = new Set([...st.reels.map((r) => r.id), ...st.notes.map((n) => n.media || n.id)]), dir = path.join(root, "data", "thumbs");
  const miss = media.filter((m) => used.has(m.id) && (m.thumbnail_url || m.media_url) && !fs.existsSync(path.join(dir, m.id + ".jpg"))).slice(0, 6);
  if (miss.length) fs.mkdirSync(dir, { recursive: true });
  await Promise.all(miss.map(async (m) => {
    try {
      const r = await fetch(m.thumbnail_url || m.media_url, { signal: AbortSignal.timeout(8000) });
      if (r.ok && /^image/.test(r.headers.get("content-type") || "")) fs.writeFileSync(path.join(dir, m.id + ".jpg"), Buffer.from(await r.arrayBuffer()));
    } catch {}
  }));

  // Saves (once a minute; views too when the main request may not have them) and new followers a day (every 15 minutes) are separate: if one fails, the rest stays live.
  const ids = st.reels.map((r) => r.id).join(), need = st.savesFor !== ids;     // a new reel: do not wait for the minute
  if (media.length && (need || now - (st.savesAt || 0) > MIN)) {
    st.savesAt = now; st.savesFor = ids; const M = direct ? "saved" : "saved,views";
    const take = (id, list) => { const o = st.media[id]; if (o) for (const x of list || []) { const v = x.values?.[0]?.value; if (Number.isFinite(v)) o[x.name === "saved" ? "saves" : "views"] = v; } };
    try {
      for (const m of (await get(`/${IG}/media?limit=${Math.min(25, media.length)}&fields=id,insights.metric(${M})`)).data || []) take(m.id, m.insights?.data);
      st.savesErr = false;
    } catch {                                                // one old post can spoil the joint request: ask for the five reels one by one
      const r = await Promise.allSettled(st.reels.map(async (x) => take(x.id, (await get(`/${x.id}/insights?metric=${M}`)).data)));
      st.savesErr = r.some((x) => x.status === "rejected");
    }
  }
  if (now - (st.dailyAt || 0) > 15 * MIN) {
    try {
      const s = Math.floor(now / 1000);
      const d = await get(`/${IG}/insights?metric=follower_count&period=day&since=${s - 10 * 86400}&until=${s}`);
      const today = la(now);
      for (const v of d.data?.[0]?.values || []) {
        const k = v.end_time.slice(0, 10);
        // Instagram fills a day 1-2 days late and says 0 until then: a 0 on the newest days is "not known yet", not a real 0.
        if (Number.isFinite(v.value) && (v.value > 0 || k < addDay(today, -3))) st.daily[k] = v.value;
      }
      st.dailyAt = now; st.dailyErr = false;
    } catch { st.dailyAt = now - 10 * MIN; st.dailyErr = st.followers >= 100; }     // under 100 followers Instagram gives no daily numbers: the own count is used
  }
}

function days() {
  const today = la(now), out = [];
  const near = (t) => st.samples.filter((s) => Math.abs(s.t - t) < 30 * MIN).sort((x, y) => Math.abs(x.t - t) - Math.abs(y.t - t))[0];
  for (let i = 6; i >= 0; i--) {
    const k = addDay(today, -i);
    let v = st.daily[k] ?? null, net = false;
    if (v === null) {                                        // own count: followers now minus followers at the day's start
      const s = near(dayStart(k)) || (i === 0 && st.samples.find((x) => x.t >= dayStart(k))), e = i === 0 ? st.samples.at(-1) : near(dayStart(addDay(k, 1)));
      if (s && e && (i === 0 || e.t > s.t)) { v = (i === 0 ? st.followers : e.f) - s.f; net = true; }
    }
    out.push({ day: k, v, net });
  }
  return out;
}

// Followers won since midnight on this PC, or since the first count of the day when the widget was not open at midnight.
function gain() {
  const m = new Date(now).setHours(0, 0, 0, 0), at = st.samples.filter((s) => Math.abs(s.t - m) < 30 * MIN).sort((x, y) => Math.abs(x.t - m) - Math.abs(y.t - m))[0], s = at || st.samples.find((x) => x.t >= m);
  return s ? { v: st.followers - s.f, from: s.t, whole: !!at } : null;
}

// A network that blocks Instagram answers 403 without Instagram's own message, or 407, which Node reports only as a failure without any reason.
let error = "", choose;
try {
  if (process.env.AVW_TEST_FAIL) throw new Error("test failure");
  const raw = TOKEN_FILE ? fs.readFileSync(TOKEN_FILE, "utf8").match(/^\uFEFF?INSTAGRAM_ACCESS_TOKEN=\s*["']?([^"'\r\n]+)/m)?.[1] : fs.readFileSync(0, "utf8");
  token = (raw || "").replace(/^\uFEFF/, "").trim();
  if (!token) throw Object.assign(new Error("no token"), { code: 190 });
  await login();
  await main();
  fs.mkdirSync(path.dirname(STATE), { recursive: true });
  fs.writeFileSync(STATE + ".tmp", JSON.stringify(st)); fs.renameSync(STATE + ".tmp", STATE);
} catch (e) {
  if (e.kind === "choose") choose = e.list.map((x) => ({ id: x.id, name: x.name }));
  error = e.kind || (e.code === 190 ? "token" : e.status === 407 || (e.status === 403 && !e.code) || (e.cause && !e.cause.message && !e.cause.code) ? "blocked" : [4, 17, 32, 613, 80002].includes(e.code) || e.status === 429 ? "limit" : refused(e) ? "permission" : "offline");
}
// Other tools on the same Instagram app share this limit and come first: the widget slows down long before they have to.
let wait = usage >= 50 ? 1800 : usage >= 30 ? 600 : usage >= 15 ? 120 : usage >= 8 ? 45 : BASE;
if (error) wait = Math.max(wait, error === "limit" ? 1800 : ["token", "blocked", "permission", "account", "choose"].includes(error) ? 600 : 30);
if (regain) wait = Math.max(wait, regain * 60);

console.log(JSON.stringify({
  error, choose, user: st.acct?.name || "", acct: st.acct?.id || "", noComments: st.level >= 2, wait, usage, ok: st.ok || 0, followers: st.followers ?? null, daily: days(), gain: gain(), savesErr: !!st.savesErr, dailyErr: !!st.dailyErr,
  reels: st.reels.map((r) => ({ ...r, ...st.media[r.id] })), notes: st.notes, baseline: st.baseline || 0,
}));
