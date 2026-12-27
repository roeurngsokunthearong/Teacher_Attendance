(() => {
    const bar = document.querySelector(".dash-progress-bar");
    if (bar instanceof HTMLElement) {
        const pct = Number(bar.dataset.presentPct || "0");
        const clamped = Math.max(0, Math.min(100, Number.isFinite(pct) ? pct : 0));
        bar.style.width = `${clamped}%`;
    }

    const searchInput = document.getElementById("dashSummarySearch");
    const tableRows = Array.from(document.querySelectorAll("#dashSummaryTable tbody tr"));
    if (searchInput instanceof HTMLInputElement) {
        searchInput.addEventListener("input", () => {
            const q = searchInput.value.trim().toLowerCase();
            for (const tr of tableRows) {
                const rowText = (tr.textContent || "").toLowerCase();
                tr.style.display = !q || rowText.includes(q) ? "" : "none";
            }
        });
    }

    const root = document.getElementById("dashChartsData");
    const ChartCtor = /** @type {any} */ (window["Chart"]);
    if (!root || typeof ChartCtor !== "function") return;

    let labels = [];
    let lateCounts = [];
    let breakdown = [0, 0, 0, 0];

    try {
        labels = JSON.parse(root.getAttribute("data-labels") || "[]");
        lateCounts = JSON.parse(root.getAttribute("data-late-counts") || "[]");
        breakdown = JSON.parse(root.getAttribute("data-breakdown") || "[0,0,0,0]");
    } catch {
        return;
    }

    const isDark = document.documentElement.getAttribute("data-theme") === "dark";
    const tickColor = isDark ? "#c4b5fd" : "#64748b";
    const gridColor = isDark ? "rgba(196, 181, 253, 0.14)" : "rgba(147, 51, 234, 0.1)";

    const lateCanvas = document.getElementById("monthlyLateChart");
    if (lateCanvas && "getContext" in lateCanvas) {
        const ctx2d = /** @type {any} */ (lateCanvas).getContext("2d");
        const grad = ctx2d && typeof ctx2d.createLinearGradient === "function"
            ? ctx2d.createLinearGradient(0, 0, 0, 240)
            : null;
        if (grad) {
            grad.addColorStop(0, "rgba(168, 85, 247, 0.36)");
            grad.addColorStop(1, "rgba(168, 85, 247, 0.02)");
        }

        const lateConfig = Object.assign(Object.create(null), {
            type: "line",
            data: {
                labels,
                datasets: [{
                    label: "Late Days",
                    data: lateCounts,
                    borderColor: "#a855f7",
                    backgroundColor: grad || "rgba(168, 85, 247, 0.16)",
                    pointBackgroundColor: "#9333ea",
                    pointRadius: 4,
                    fill: true,
                    tension: 0.4
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: { legend: { display: false } },
                scales: {
                    x: { ticks: { color: tickColor }, grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0, color: tickColor }, grid: { color: gridColor } }
                }
            }
        });

        new ChartCtor(lateCanvas, lateConfig);
    }

    const breakdownCanvas = document.getElementById("todayBreakdownChart");
    if (breakdownCanvas) {
        const breakdownConfig = Object.assign(Object.create(null), {
            type: "bar",
            data: {
                labels: ["Present", "Late", "Leave", "Absent"],
                datasets: [{
                    label: "Teachers",
                    data: breakdown,
                    backgroundColor: ["#22c55e", "#f59e0b", "#a855f7", "#6366f1"],
                    borderRadius: 10,
                    maxBarThickness: 44
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: { legend: { display: false } },
                scales: {
                    x: { ticks: { color: tickColor }, grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0, color: tickColor }, grid: { color: gridColor } }
                }
            }
        });

        new ChartCtor(breakdownCanvas, breakdownConfig);
    }
})();
