// Test only: small helpers, put into the game's page by test.ps1.
if (!window.errs) { window.errs = []; addEventListener('error', e => errs.push(e.message + ' ' + (e.filename || '').split('/').pop() + ':' + e.lineno)); addEventListener('unhandledrejection', e => errs.push('rejected ' + (e.reason && e.reason.stack || e.reason))); }
window.wait = ms => new Promise(r => setTimeout(r, ms));
window.till = async (f, ms = 60000) => { const t = performance.now(); const ok = () => { try { return !!f(); } catch { return false; } }; while (!ok() && performance.now() - t < ms) await wait(100); return ok(); };
window.prep = async (name, d) => { await till(() => UI.name); if (UI.now.any) UI.now.any(); await wait(400); fe.test = .95; fe.G.set('gfx', 'light'); fe.G.set('name', name); fe.G.set('driver', d); };
window.skip = async s => { fe.hold = true; const t = performance.now(); for (let i = 0; i < s * 60 && performance.now() - t < 40000; i++) { fe.tick(1 / 60); if (i % 60 === 59) await wait(0); } fe.draw(1 / 60); fe.hold = false; };
