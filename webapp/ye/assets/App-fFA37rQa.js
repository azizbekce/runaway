import { c as e, s as n } from "./index-Cl1073_0.js";
import { f as a, h as i, i as c, l, m as o, p as m, s as f, u as b } from "./useHandTracking-B2IEYkzv.js";

var j = e(), w = n();

function useResponsiveLayout(stageRef) {
  const calcLayout = (forcedW, forcedH) => {
    const vw = (typeof forcedW === "number" && forcedW > 0) ? forcedW : (document.documentElement.clientWidth || window.innerWidth);
    const vh = (typeof forcedH === "number" && forcedH > 0) ? forcedH : (document.documentElement.clientHeight || window.innerHeight);
    const isPortrait = vh > vw && vw < 700;
    if (isPortrait) return { scale: 1, portrait: true };
    const natW = 1120;
    const natH = 790;
    const padX = Math.max(8, Math.min(36, vw * 0.025));
    const padY = Math.max(8, Math.min(36, vh * 0.025));
    const s = Math.max(0.22, Math.min((vw - padX * 2) / natW, (vh - padY * 2) / natH, 1.25));
    return { scale: s, portrait: false };
  };

  const [layout, setLayout] = (0, j.useState)(() => calcLayout());

  (0, j.useEffect)(() => {
    let t1 = 0, t2 = 0, rafId = 0;

    const compute = (forcedW, forcedH) => {
      const next = calcLayout(forcedW, forcedH);
      setLayout(prev =>
        prev.portrait === next.portrait && Math.abs(prev.scale - next.scale) < 0.002 ? prev : next
      );
    };

    window.__syncViewport = (w, h) => compute(w, h);

    const scheduleCompute = () => {
      compute();
      cancelAnimationFrame(rafId);
      rafId = requestAnimationFrame(() => compute());
      clearTimeout(t1);
      clearTimeout(t2);
      t1 = window.setTimeout(() => compute(), 120);
      t2 = window.setTimeout(() => compute(), 320);
    };

    scheduleCompute();
    window.addEventListener("resize", scheduleCompute);
    window.addEventListener("orientationchange", scheduleCompute);
    const mq = window.matchMedia ? window.matchMedia("(orientation: portrait)") : null;
    if (mq && mq.addEventListener) mq.addEventListener("change", scheduleCompute);
    if (window.visualViewport) {
      window.visualViewport.addEventListener("resize", scheduleCompute);
    }

    let ro = null;
    if (typeof ResizeObserver !== "undefined" && stageRef.current) {
      ro = new ResizeObserver(() => compute());
      ro.observe(stageRef.current);
    }

    return () => {
      delete window.__syncViewport;
      cancelAnimationFrame(rafId);
      clearTimeout(t1);
      clearTimeout(t2);
      window.removeEventListener("resize", scheduleCompute);
      window.removeEventListener("orientationchange", scheduleCompute);
      if (mq && mq.removeEventListener) mq.removeEventListener("change", scheduleCompute);
      if (window.visualViewport) {
        window.visualViewport.removeEventListener("resize", scheduleCompute);
      }
      if (ro) ro.disconnect();
    };
  }, [stageRef]);

  return layout;
}

function R() {
  const [muted, setMutedState] = (0, j.useState)(false);
  const [v, y] = (0, j.useState)(null);
  const [R_hit, k] = (0, j.useState)(false);
  const [I, H] = (0, j.useState)(false);
  const { initAudioContext: L, triggerPad: F, stopAll: M, isLoaded: $, isInitialized: z, analyserNode: D, setMuted } = f();
  const U = (0, j.useRef)(new Map());
  const stageRef = (0, j.useRef)(null);
  const { scale, portrait } = useResponsiveLayout(stageRef);

  const toggleMute = (0, j.useCallback)(() => {
    setMutedState(prev => {
      const next = !prev;
      if (setMuted) setMuted(next);
      return next;
    });
  }, [setMuted]);

  c();
  (0, j.useEffect)(() => { L(); }, [L]);

  const le = (0, j.useCallback)(padId => {
    const padCfg = i.find(item => item.id === padId);
    if (!padCfg) return;
    const el = U.current.get(padId);
    if (el) {
      const glow = "#f5a623" === padCfg.color ? "glow-amber"
        : "#e74c3c" === padCfg.color ? "glow-red"
        : "#9b59b6" === padCfg.color ? "glow-purple"
        : "glow-grey";
      el.classList.add("active", glow);
      setTimeout(() => el.classList.remove("active", glow), 120);
    }
    if ("reset" === padCfg.type) {
      M();
      y(null);
      return;
    }
    if ("info" === padCfg.type) {
      H(prev => !prev);
      return;
    }
    if ("camtoggle" === padCfg.type) {
      toggleMute();
      return;
    }
    if ("loop" === padCfg.type) {
      y(prev => prev === padId ? null : padId);
    }
    F(padId);
    k(true);
  }, [F, M, toggleMute]);

  (0, j.useEffect)(() => {
    const onKeyDown = ev => {
      if ("Escape" === ev.key) { H(false); return; }
      if (ev.repeat) return;
      const padId = o[ev.key.toLowerCase()];
      if (padId) {
        ev.preventDefault();
        le(padId);
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [le]);

  return (0, w.jsxs)("div", {
    className: "app-stage" + (portrait ? " portrait-mode" : " desktop-mode"),
    children: [
      (0, w.jsx)("div", { className: "app-background" }),
      z && !$ && (0, w.jsx)("div", { className: "loading-bar" }),
      (0, w.jsx)(l, {}),
      (0, w.jsx)("div", {
        className: "app",
        children: (0, w.jsxs)("div", {
          ref: stageRef,
          className: "mpc-scale-box",
          style: portrait ? undefined : { transform: `scale(${scale})` },
          children: [
            (0, w.jsx)(a, { analyserNode: D, darkMode: !portrait }),
            (0, w.jsx)("div", {
              className: "mpc-wrapper",
              children: (0, w.jsx)(m, {
                onPadTrigger: le,
                padRefs: U,
                loopingPadId: v,
                cameraActive: false,
                isMuted: muted,
                highlightPadId: !R_hit ? "piano1" : null
              })
            })
          ]
        })
      }),
      I && (0, w.jsxs)(b, {
        title: "RUNAWAY — AZIZBEKCE",
        onClose: () => H(false),
        children: [
          (0, w.jsx)("p", {
            className: "info-popup__text",
            children: "An interactive azizbekce MPC loaded with Kanye West's iconic Runaway, crafted for offline desktop & mobile play. Play the piano keys from the Runaway intro, trigger vocal samples, and loop the instrumental."
          }),
          (0, w.jsxs)("div", {
            className: "info-popup__section",
            children: [
              (0, w.jsx)("h3", { children: "Controls" }),
              (0, w.jsxs)("ul", {
                children: [
                  (0, w.jsxs)("li", { children: [(0, w.jsx)("strong", { children: "Keyboard:" }), " Keys A–K for piano, Z for beat loop, X/C/V/B for vocal samples, N to stop, M to mute"] }),
                  (0, w.jsxs)("li", { children: [(0, w.jsx)("strong", { children: "Fullscreen:" }), " Press F11 on desktop"] }),
                  (0, w.jsxs)("li", { children: [(0, w.jsx)("strong", { children: "Mouse / Touch:" }), " Click or tap any pad"] })
                ]
              })
            ]
          })
        ]
      })
    ]
  });
}

export { R as default };
