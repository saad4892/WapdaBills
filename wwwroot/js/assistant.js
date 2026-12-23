/* Apna Bills — AI Assistant chat client (/assistant).
   Plain fetch JSON to /api/assistant/chat. No framework. The mascot state
   lives on #meterDost (data-state); the server only hints success/error —
   listening / thinking / responding are driven here from real activity. */
(function () {
    "use strict";

    var CONV_KEY = "iwapda.assistant.conversation";
    var messagesEl = document.getElementById("assistantMessages");
    var formEl = document.getElementById("assistantForm");
    var inputEl = document.getElementById("assistantInput");
    var sendBtn = document.getElementById("assistantSend");
    var chipsEl = document.getElementById("assistantChips");
    var meterEl = document.getElementById("meterDost");
    var speechEl = document.getElementById("meterSpeech");
    var stateLabelEl = document.getElementById("meterStateLabel");
    var tapBtn = document.getElementById("meterTap");
    if (!messagesEl || !formEl || !inputEl) return;

    var conversationId = null;
    try { conversationId = localStorage.getItem(CONV_KEY); } catch (e) { /* storage unavailable */ }
    var busy = false;
    var settleTimer = null;
    var typingTimer = null;
    var chipsHidden = false;

    /* Suggestion chips ("capsules"): visible when the chat starts so the
       user sees the quick actions first; hidden as soon as the user
       types or sends, so they stop crowding the messages (Saad
       2026-12-09 — the messages hide behind them). A fresh set of
       follow-ups from the server (e.g. after a bill is found) shows
       again; the same default set re-rendered does not. */
    function hideChips() {
        if (!chipsEl || chipsHidden) return;
        chipsHidden = true;
        chipsEl.classList.add("is-hidden");
    }
    function currentChips() {
        if (!chipsEl) return "";
        var out = [];
        var btns = chipsEl.querySelectorAll("[data-chip]");
        for (var i = 0; i < btns.length; i++) out.push(btns[i].getAttribute("data-chip"));
        return out.join("|");
    }

    var STATE_LINES = {
        en: {
            idle: "Assalam-o-Alaikum! Main Meter Dost hoon — aapka electricity bill assistant.",
            listening: "Ji, bataiye — main sun raha hoon.",
            thinking: "Ek minute… maloomat dhoondh raha hoon.",
            responding: "Ye rahi aapki maloomat!",
            success: "Mil gaya! Aapka bill tayyar hai.",
            error: "Oh ho, bill nahi mila. Dobara check karte hain?"
        },
        ur: {
            idle: "السلام علیکم! میں میٹر دوست ہوں — آپ کا بجلی بل اسسٹنٹ۔",
            listening: "جی، بتائیے — میں سن رہا ہوں۔",
            thinking: "ایک منٹ… معلومات ڈھونڈ رہا ہوں۔",
            responding: "یہ رہی آپ کی معلومات!",
            success: "مل گیا! آپ کا بل تیار ہے۔",
            error: "اوہ، بل نہیں ملا۔ دوبارہ چیک کرتے ہیں؟"
        }
    };

    var WELCOME = {
        en: "Assalam-o-Alaikum! I am Meter Dost, your electricity bill assistant. Tell me your company (for example LESCO) and the 14-digit reference number from the top of your bill — or tap a quick action below.",
        ur: "السلام علیکم! میں میٹر دوست ہوں، آپ کا بجلی بل اسسٹنٹ۔ مجھے اپنی کمپنی (مثال کے طور پر LESCO) اور بل کے اوپر سے 14 ہندسوں والا حوالہ نمبر بتائیں — یا نیچے سے کوئی شارٹ کٹ دبائیں۔"
    };

    /* Friendly failure text for the chat bubble. A technical error (an HTML
       error page, a dropped request) must never appear as a bubble: the raw
       message used to show as "Unexpected token '<'..." (Saad 2026-12-10). */
    var FRIENDLY_ERROR = {
        en: "Sorry, something went wrong. Please try again.",
        ur: "معذرت، کچھ مسئلہ ہوا۔ دوبارہ کوشش کریں۔"
    };

    function pageLang() {
        var lang = document.documentElement.lang || "en";
        return lang === "ur" ? "ur" : "en";
    }

    function lines() { return STATE_LINES[pageLang()] || STATE_LINES.en; }

    function setState(name, opts) {
        opts = opts || {};
        if (!meterEl) return;
        if (["idle", "listening", "thinking", "responding", "success", "error"].indexOf(name) === -1) name = "idle";
        meterEl.setAttribute("data-state", name);
        if (stateLabelEl) stateLabelEl.textContent = name.charAt(0).toUpperCase() + name.slice(1);
        if (speechEl) speechEl.textContent = opts.speech || lines()[name] || lines().idle;
        if (settleTimer) { clearTimeout(settleTimer); settleTimer = null; }
        if (opts.settleAfter) {
            settleTimer = setTimeout(function () {
                if (meterEl.getAttribute("data-state") === name) setState("idle");
            }, opts.settleAfter);
        }
    }

    /* Energy particles (12 per stage), same as the approved preview. */
    (function particles() {
        var box = meterEl ? meterEl.querySelector(".particles") : null;
        if (!box) return;
        if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
        for (var i = 0; i < 12; i++) {
            var p = document.createElement("span");
            var kind = i % 4 === 0 ? " bolt" : (i % 3 === 0 ? " green" : "");
            p.className = "particle" + kind;
            var size = kind ? 9 + Math.random() * 8 : 4 + Math.random() * 5;
            p.style.width = size + "px";
            p.style.height = (kind ? size * 1.5 : size) + "px";
            p.style.left = (6 + Math.random() * 88) + "%";
            p.style.animationDuration = (4.5 + Math.random() * 4) + "s";
            p.style.animationDelay = (-Math.random() * 7) + "s";
            box.appendChild(p);
        }
    })();

    function scrollDown() {
        messagesEl.scrollTop = messagesEl.scrollHeight;
    }

    function linkify(text) {
        return text.replace(/(https?:\/\/[^\s]+)/g, function (url) {
            var safe = url.replace(/"/g, "&quot;");
            return '<a href="' + safe + '" target="_blank" rel="noopener">' + safe + "</a>";
        });
    }

    function addSources(sources) {
        if (!sources || !sources.length) return;
        var div = document.createElement("div");
        div.className = "assistant-sources";
        var label = pageLang() === "ur" ? "ذرائع:" : "Sources:";
        var links = sources.map(function (s) {
            return '<a href="' + escapeHtml(s.url || "") + '" target="_blank" rel="noopener">' +
                escapeHtml(s.title || s.url || "") + "</a>";
        }).join(" · ");
        div.innerHTML = "<span>" + escapeHtml(label) + "</span> " + links;
        messagesEl.appendChild(div);
        scrollDown();
    }

    function addBubble(text, who, lang) {
        var div = document.createElement("div");
        div.className = "assistant-msg assistant-msg--" + who;
        if (lang) div.setAttribute("dir", lang === "ur" ? "rtl" : "ltr");
        div.innerHTML = linkify(escapeHtml(text));
        messagesEl.appendChild(div);
        scrollDown();
        return div;
    }

    function escapeHtml(text) {
        return text
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;");
    }

    function addTyping() {
        var div = document.createElement("div");
        div.className = "assistant-msg assistant-msg--assistant assistant-typing";
        div.setAttribute("aria-label", "Meter Dost is typing");
        div.innerHTML = '<span></span><span></span><span></span>';
        messagesEl.appendChild(div);
        scrollDown();
        return div;
    }

    /* Bill card: only the eight real backend fields, empty ones hidden.
       PayableAfter is the total payable AFTER the due date — never labelled
       "surcharge". "View full bill" goes to the existing /Bill/Result page. */
    var FIELD_LABELS = {
        en: {
            Name: "Consumer name", Reference: "Reference number", ConsumerId: "Consumer ID",
            BillMonth: "Bill month", DueDate: "Due date",
            PayableWithin: "Payable within due date", PayableAfter: "Payable after due date",
            Units: "Units used", viewFull: "View full bill", downloadPdf: "Download PDF"
        },
        ur: {
            Name: "صارف کا نام", Reference: "حوالہ نمبر", ConsumerId: "کنزیومر آئی ڈی",
            BillMonth: "بل کا مہینہ", DueDate: "Due date",
            PayableWithin: "Due date کے اندر قابل ادائیگی", PayableAfter: "Due date کے بعد قابل ادائیگی",
            Units: "استعمال شدہ یونٹ", viewFull: "مکمل بل دیکھیں", downloadPdf: "PDF ڈاؤن لوڈ کریں"
        }
    };

    function addBillCard(card) {
        var labels = FIELD_LABELS[pageLang()] || FIELD_LABELS.en;
        var rows = "";
        var fields = [
            ["Name", card.name, false], ["Reference", card.reference, false],
            ["ConsumerId", card.consumerId, false], ["BillMonth", card.billMonth, false],
            ["DueDate", card.dueDate, true],
            ["PayableWithin", card.payableWithin ? "Rs " + card.payableWithin : "", true],
            ["PayableAfter", card.payableAfter ? "Rs " + card.payableAfter : "", false],
            ["Units", card.units, false]
        ];
        fields.forEach(function (f) {
            var key = f[0], value = f[1] || "", strong = f[2];
            if (!value) return; // empty backend field: hidden, never rendered
            rows += '<div class="assistant-bill__row' + (strong ? " is-strong" : "") + '">' +
                '<span>' + escapeHtml(labels[key] || key) + '</span>' +
                '<strong>' + escapeHtml(value) + "</strong></div>";
        });
        var cardEl = document.createElement("div");
        cardEl.className = "assistant-bill";
        cardEl.innerHTML =
            '<div class="assistant-bill__head"><span>' + escapeHtml(card.providerName || "Electricity bill") + "</span></div>" +
            rows +
            (card.resultUrl
                ? '<div class="assistant-actions">' +
                  '<a class="assistant-action assistant-action--view" href="' + escapeHtml(card.resultUrl) + '">' + escapeHtml(labels.viewFull) + '</a>' +
                  '<button type="button" class="assistant-action assistant-action--download" data-download-url="' +
                  escapeHtml(card.resultUrl.replace("/Bill/Result", "/Bill/Download")) + '">' + escapeHtml(labels.downloadPdf) + '</button></div>'
                : "");
        messagesEl.appendChild(cardEl);
        scrollDown();
        /* Pre-load the hidden bill document so a later Download tap can
           capture the bill photo at once. */
        prepareBillPhoto(card);
    }

    /* View / Download buttons under a reply (server Actions). Download
       uses the same photo-capture download as the auto-download turn. */
    function addActions(actions) {
        if (!actions || !actions.length) return;
        var div = document.createElement("div");
        div.className = "assistant-actions";
        actions.forEach(function (a) {
            if (!a || !a.url) return;
            if (a.kind === "download") {
                var b = document.createElement("button");
                b.type = "button";
                b.className = "assistant-action assistant-action--download";
                b.textContent = a.label || "Download PDF";
                b.setAttribute("data-download-url", a.url);
                div.appendChild(b);
            } else {
                var link = document.createElement("a");
                link.className = "assistant-action assistant-action--view";
                link.href = a.url;
                link.textContent = a.label || "View full bill";
                div.appendChild(link);
            }
        });
        if (div.childNodes.length) { messagesEl.appendChild(div); scrollDown(); }
    }
    messagesEl.addEventListener("click", function (e) {
        var btn = e.target.closest("[data-download-url]");
        if (btn) downloadWithPhoto(btn.getAttribute("data-download-url"));
    });

    function typeReply(text, lang, done) {
        var bubble = addBubble("", "assistant", lang);
        var i = 0;
        var step = Math.max(1, Math.floor(text.length / 90));
        var timer = setInterval(function () {
            i += step;
            bubble.innerHTML = linkify(escapeHtml(text.slice(0, i)));
            scrollDown();
            if (i >= text.length) {
                clearInterval(timer);
                bubble.innerHTML = linkify(escapeHtml(text));
                scrollDown();
                if (done) done();
            }
        }, 14);
    }

    /* Triggers a real browser download (attachment) without navigating
       the chat tab away: a temporary anchor with target _blank. Used
       for the assistant's DownloadUrl — the user never sees a link. */
    function triggerDownload(url) {
        var a = document.createElement("a");
        a.href = url;
        a.target = "_blank";
        a.rel = "noopener";
        a.setAttribute("download", "");
        document.body.appendChild(a);
        a.click();
        setTimeout(function () { if (a.parentNode) a.parentNode.removeChild(a); }, 500);
    }

    /* Hidden bill photo for the PDF (Saad 2026-12-11): the assistant has
       no visible bill, so its Download used to fetch the PDF directly and
       the photo never appeared. A hidden off-screen iframe now loads the
       same bill document the result page shows (the lookup is cached, so
       this is no second CAPTCHA); Download captures the bill photo from
       it first, uploads it, and only then starts the download. Any
       failure still downloads the PDF, just without the photo. */
    var billFrame = null;
    var billFrameUrl = "";
    function billDocumentUrl(resultUrl) {
        if (!resultUrl) return "";
        return resultUrl.replace("/Bill/Result", "/Bill/Document");
    }
    function prepareBillPhoto(card) {
        var docUrl = billDocumentUrl(card && card.resultUrl);
        prepareBillDocument(docUrl);
    }
    function prepareBillDocument(docUrl) {
        if (!docUrl) return;
        if (!billFrame) {
            billFrame = document.createElement("iframe");
            billFrame.setAttribute("aria-hidden", "true");
            billFrame.tabIndex = -1;
            billFrame.style.cssText = "position:fixed;left:-10000px;top:0;width:794px;height:900px;border:0;pointer-events:none;";
            document.body.appendChild(billFrame);
        }
        if (billFrameUrl !== docUrl) {
            billFrameUrl = docUrl;
            billFrame.src = docUrl;
        }
    }
    function downloadWithPhoto(url) {
        if (!url) return;
        /* The download-intent reply carries no bill card, so the hidden
           bill frame may never have been prepared (that is how the real
           bill picture went missing from Meter Dost PDFs). Derive the
           bill document from the download URL itself and load it now. */
        prepareBillDocument(url.replace("/Bill/Download", "/Bill/Document"));
        if (!billFrame || !billFrame.contentWindow) { triggerDownload(url); return; }
        var q = new URLSearchParams((url.split("?")[1] || ""));
        var done = false;
        var finish = function () {
            if (done) return;
            done = true;
            triggerDownload(url);
        };
        /* The bill renders async inside the hidden frame, so wait for its
           viewport to appear before asking for the photo. */
        var waited = 0;
        var waitForBill = function () {
            var hasBill = false;
            try { hasBill = !!(billFrame.contentDocument && billFrame.contentDocument.querySelector(".bill-canvas-viewport")); } catch (e) { hasBill = false; }
            if (hasBill) { requestPhoto(); return; }
            waited += 500;
            if (waited >= 20000) { finish(); return; }
            setTimeout(waitForBill, 500);
        };
        var requestPhoto = function () {
            var onCapture = function (ev) {
                if (!ev.data || ev.data.source !== "wapda-bill-capture" || ev.source !== billFrame.contentWindow) return;
                window.removeEventListener("message", onCapture);
                if (!ev.data.image) {
                    if (ev.data.error && window.console) console.warn("Bill photo capture failed:", ev.data.error);
                    finish(); return;
                }
                fetch("/Bill/BillImage", {
                    method: "POST",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({ company: q.get("company"), number: q.get("number"), by: q.get("by"), ru: q.get("ru"), image: ev.data.image })
                }).then(function (res) {
                    if (!res.ok && window.console) console.warn("Bill photo upload rejected:", res.status);
                }).catch(function () { /* photo optional: download anyway */ }).finally(finish);
            };
            window.addEventListener("message", onCapture);
            billFrame.contentWindow.postMessage({ source: "wapda-bill-capture" }, location.origin);
            setTimeout(finish, 20000);
        };
        waitForBill();
    }

    function send(text) {
        if (busy) return;
        var message = (text || "").trim();
        if (!message) return;
        busy = true;
        hideChips();
        sendBtn.disabled = true;
        inputEl.value = "";
        addBubble(message, "user", null);
        setState("thinking");
        var typing = addTyping();

        var lang = pageLang();
        fetch("/api/assistant/chat", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ conversationId: conversationId, message: message, lang: lang })
        })
            .then(function (res) {
                if (!res.ok) return res.json().catch(function () { return {}; }).then(function (body) {
                    throw new Error((body && body.error) || ("Request failed: " + res.status));
                });
                return res.json().catch(function () {
                    throw new Error("Bad response");
                });
            })
            .then(function (data) {
                if (typing.parentNode) typing.parentNode.removeChild(typing);
                if (data.conversationId) {
                    conversationId = data.conversationId;
                    try { localStorage.setItem(CONV_KEY, conversationId); } catch (e) { /* ignore */ }
                }
                setState("responding");
                /* Load the hidden bill frame before downloading, so the
                   photo capture has a bill to capture (the card is added
                   below, after the reply types out). */
                if (data.billCard) prepareBillPhoto(data.billCard);
                if (data.actions) data.actions.forEach(function (a) {
                    if (a && a.kind === "download" && a.url) prepareBillDocument(a.url.replace("/Bill/Download", "/Bill/Document"));
                });
                if (data.downloadUrl) downloadWithPhoto(data.downloadUrl);
                /* An empty reply (download-only turn) must not create an
                   empty assistant bubble: run the completion directly. */
                var finish = function () {
                    if (data.billCard) addBillCard(data.billCard);
                    if (data.actions && data.actions.length) addActions(data.actions);
                    if (data.sources && data.sources.length) addSources(data.sources);
                    if (data.mascotState === "success") {
                        setState("success", { settleAfter: 4500 });
                    } else if (data.mascotState === "error") {
                        setState("error", { settleAfter: 4500 });
                    } else {
                        setState("idle");
                    }
                };
                if (data.reply) {
                    typeReply(data.reply, data.lang || lang, finish);
                } else {
                    finish();
                }
                if (data.quickReplies && data.quickReplies.length) renderChips(data.quickReplies);
            })
            .catch(function (err) {
                if (typing.parentNode) typing.parentNode.removeChild(typing);
                setState("error", { settleAfter: 4500 });
                if (window.console && console.error) console.error("Assistant chat failed:", err);
                addBubble(FRIENDLY_ERROR[pageLang()] || FRIENDLY_ERROR.en, "assistant", lang);
            })
            .finally(function () {
                busy = false;
                sendBtn.disabled = false;
                inputEl.focus();
            });
    }

    function renderChips(chips) {
        if (!chipsEl) return;
        var next = (chips || []).join("|");
        var same = next === currentChips();
        chipsEl.innerHTML = "";
        chips.forEach(function (chip) {
            var b = document.createElement("button");
            b.type = "button";
            b.textContent = chip;
            b.setAttribute("data-chip", chip);
            chipsEl.appendChild(b);
        });
        /* A fresh set of follow-ups (different from the current chips)
           shows again; the same default set re-rendered after a generic
           reply stays hidden, so it never crowds the messages again. */
        if (!same) {
            chipsHidden = false;
            chipsEl.classList.remove("is-hidden");
        }
    }

    formEl.addEventListener("submit", function (e) {
        e.preventDefault();
        send(inputEl.value);
    });

    chipsEl.addEventListener("click", function (e) {
        var btn = e.target.closest("[data-chip]");
        if (btn) send(btn.getAttribute("data-chip"));
    });

    inputEl.addEventListener("input", function () {
        if (inputEl.value.trim()) hideChips();
        if (busy) return;
        setState("listening");
        if (typingTimer) clearTimeout(typingTimer);
        typingTimer = setTimeout(function () {
            if (meterEl.getAttribute("data-state") === "listening") setState("idle");
        }, 2500);
    });

    inputEl.addEventListener("focus", function () {
        if (!busy && inputEl.value.trim()) setState("listening");
    });

    if (tapBtn) {
        tapBtn.addEventListener("click", function () {
            if (busy) return;
            setState("responding", { settleAfter: 2600 });
        });
    }

    /* Welcome message on load; idle loop runs on its own. */
    addBubble(WELCOME[pageLang()] || WELCOME.en, "assistant", pageLang());
    setState("idle");
})();
