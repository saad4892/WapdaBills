/* Apna Bills — EN/UR toggle (v4).
   Urdu-only dictionary: English is NEVER stored here. On init the live
   server-rendered text of every [data-i18n] element is captured as its
   English value, so an admin edit in Site Content survives a toggle to
   Urdu and back. Elements whose key has no Urdu entry stay English.
   Persistence: localStorage key "iwapda-lang" ("en" | "ur"), default "en".
   The pre-paint <script> in _Layout already set <html> lang/dir; this
   file owns the dictionary swap and the toggle buttons. */
(function () {
    "use strict";

    /* Urdu strings only. Prototype §4 strings are verbatim; the rest are
       plain Urdu for chrome labels. Hero + homepage-section headings and
       the DISCO hub chrome were added to this dictionary by the 2026-12-05
       layout audit (Saad: Urdu mode still showed too much English) — they
       translate the CURRENT admin text. If an admin later edits the
       English hero/section copy in Site Content, the Urdu entry here must
       be updated to match. Long-form admin content (FAQ bodies, guide
       bodies, DISCO descriptions, footer mission/disclaimer) is still
       intentionally NOT in this dictionary (spec §7.2 decision (a)). */
    var DICT = {
        "brand.name": "اپنا بلز",
        "brand.tagline": "آن لائن بجلی کا بل چیک کریں — پورے پاکستان کے لیے",
        "skip.link": "مواد پر جائیں",
        "nav.home": "ہوم",
        "nav.cta": "بل چیک کریں",
        "nav.menu.discos": "کمپنیاں",
        "nav.menu.regions": "علاقے",
        "nav.menu.tools": "ٹولز اور کیلکولیٹر",
        "nav.menu.guides": "رہنمائی و مدد",
        "nav.mobile.title": "مینیو",
        "nav.mobile.check": "بل چیک کریں",
        "nav.open": "مینیو کھولیں",
        "nav.close": "مینیو بند کریں",
        "nav.assistant": "اے آئی اسسٹنٹ",
        "assistant.meter.hello": "السلام علیکم! میں میٹر دوست ہوں — آپ کا بجلی بل اسسٹنٹ۔",
        "assistant.widget.hello": "ہائے! میں میٹر دوست ہوں",
        "assistant.widget.help": "آج کیا مدد کر سکتا ہوں؟",
        "assistant.meter.status": "حالت",
        "assistant.hero.eyebrow": "سمارٹ بجلی اسسٹنٹ",
        "assistant.hero.h1": "اپنے سمارٹ بجلی اسسٹنٹ سے ملیں",
        "assistant.hero.lead": "آپ کا بجلی کا بل، سیکنڈوں میں سمجھایا گیا۔ میٹر دوست کو بس بتائیں آپ کو کیا چاہیے — انگریزی، اردو یا رومن اردو میں — اور وہ سرکاری ریکارڈ سے آپ کا اصل بل نکال دے گا۔",
        "assistant.point.1": "صرف اصل بل — براہ راست سرکاری PITC ریکارڈ سے۔",
        "assistant.point.2": "اکاؤنٹ کی ضرورت نہیں۔ کوئی فیس نہیں۔",
        "assistant.point.3": "انگریزی، اردو یا رومن اردو — آپ کی مرضی۔",
        "assistant.chat.title": "میٹر دوست سے چیٹ کریں",
        "assistant.chat.hint": "بل چیک کرنے میں 10–20 سیکنڈ لگتے ہیں۔",
        "assistant.chip.bill": "میرا بل چیک کریں",
        "assistant.chip.due": "Due Date معلوم کریں",
        "assistant.chip.understand": "بل سمجھیں",
        "assistant.chip.download": "بل ڈاؤن لوڈ کریں",
        "assistant.input.label": "اپنا پیغام لکھیں",
        "assistant.input.ph": "اپنا پیغام لکھیں… مثال: LESCO 04115111184500",
        "assistant.send": "بھیجیں",
        "assistant.note": "میٹر دوست صرف وہی دکھاتا ہے جو سرکاری بل ریکارڈ میں ہے۔ وہ کبھی رقم، تاریخ یا ادائیگی کی حالت نہیں گھڑتا۔",
        "notice.label": "نوٹس",
        "notice.text": "پاکستان کی کسی بھی بجلی کمپنی کا تازہ بل دیکھنے کے لیے پچھلے بل پر چھپا ہوا 14 ہندسوں والا حوالہ نمبر درج کریں۔",
        "hero.eyebrow": "مفت ڈپلیکیٹ بل چیکر",
        "hero.h1.before": "اپنا",
        "hero.h1.highlight": "بجلی کا بل",
        "hero.h1.after": "آن لائن سیکنڈوں میں چیک کریں",
        "hero.lead": "لیسکو، میپکو، آئیسکو، کے الیکٹرک، فیسکو، پیسکو، گیپکو، ہیسکو، سیپکو اور کیسکو کے لیے تیز، مفت، لائیو ڈپلیکیٹ بل — ساتھ ہی ہازیکو اور ٹیسکو بھی۔",
        "hero.trust.1": "لائیو ڈیٹا",
        "hero.trust.1.sub": "PITC سے",
        "hero.trust.2": "مفت سروس",
        "hero.trust.2.sub": "ہمیشہ کے لیے",
        "hero.trust.3": "اکاؤنٹ کی ضرورت نہیں",
        "hero.trust.3.sub": "کسی بھی وقت چیک کریں",
        "hero.trust.4": "تمام 12 ڈسکوز",
        "trust.1.label": "پورے پاکستان میں بجلی کی ڈسٹری بیوشن کمپنیاں",
        "trust.2.label": "علاقے — پنجاب، سندھ، خیبر پختونخوا، بلوچستان اور اسلام آباد",
        "trust.3.value": "10–20 سیکنڈ",
        "trust.3.label": "لائیو بل آنے کا معمول کا وقت",
        "trust.4.value": "0 روپے",
        "trust.4.label": "ہمیشہ مفت — نہ اکاؤنٹ، نہ فیس، نہ قطار",
        "checker.company.hint": "اپنے بل پر چھپی ہوئی کمپنی منتخب کریں۔",
        "checker.hint": "بل لانے میں 10–20 سیکنڈ لگ سکتے ہیں۔ اگر U سے نہ ملے تو R خودبخود آزمایا جاتا ہے۔",
        "checker.heading": "اپنا بل چیک کریں",
        "checker.intro": "اپنی ڈسٹری بیوشن کمپنی منتخب کریں، اپنے بل کا نمبر درج کریں اور لائیو ڈپلیکیٹ دیکھیں۔",
        "checker.mode.refno": "14 ہندسوں والا حوالہ نمبر",
        "checker.mode.customerid": "10 ہندسوں والی کسٹمر آئی ڈی",
        "checker.label.company": "ڈسکو منتخب کریں",
        "checker.company.placeholder": "ڈسکو منتخب کریں",
        "checker.label.number": "حوالہ نمبر",
        "checker.trySample": "نمونہ آزمائیں",
        "checker.code.label": "کوڈ",
        "checker.code.urban": "U — شہری",
        "checker.code.rural": "R — دیہی",
        "checker.refhelp.link": "حوالہ نمبر کہاں ملے گا؟",
        "checker.ke.cta": "K-Electric بل کھولیں",
        "checker.save": "حوالہ نمبر اس ڈیوائس پر محفوظ کریں",
        "checker.submit": "بل چیک کریں",
        "checker.submit.ke": "K-Electric کھولیں",
        "checker.recent": "حالیہ تلاشیں",
        "checker.recent.empty": "ابھی کوئی حالیہ تلاش نہیں۔",
        "checker.msg.nocompany": "پہلے بجلی کی کمپنی منتخب کریں۔",
        "checker.msg.shortid": "کسٹمر آئی ڈی درج کریں (کم از کم 8 ہندسے)۔",
        "checker.msg.shortref": "14 ہندسوں والا حوالہ نمبر درج کریں۔",
        "checker.msg.checking": "لائیو بل لایا جا رہا ہے (10–20 سیکنڈ)۔۔۔",
        "checker.loader.title": "بل چیک ہو رہا ہے…",
        "checker.loader.sub": "سرور سے بل کی تفصیل منگوائی جا رہی ہے، بس چند سیکنڈ انتظار کریں",
        "checker.number.placeholder.refno": "مثلاً 04115111184500",
        "checker.number.placeholder.appno": "مثلاً 1234567890",
        "tab.home": "ہوم",
        "tab.bills": "میرے بل",
        "tab.history": "تاریخچہ",
        "table.company": "کمپنی",
        "table.coverage": "علاقہ",
        "disco.eyebrow": "آپ کی کمپنی",
        "disco.heading": "اپنی بجلی کی ڈسٹری بیوشن کمپنی منتخب کریں",
        "disco.lead": "ہر بل پر اس کی کمپنی کا نام ہوتا ہے۔ نیچے سے اپنی کمپنی چنیں — یا پہلے علاقے کے حساب سے فلٹر کریں۔",
        "disco.filter.all": "تمام علاقے",
        "disco.filter.punjab": "پنجاب",
        "disco.filter.islamabad": "اسلام آباد",
        "disco.filter.khyber-pakhtunkhwa": "خیبر پختونخوا",
        "disco.filter.sindh": "سندھ",
        "disco.filter.balochistan": "بلوچستان",
        "disco.filter.kashmir": "کشمیر اور گلگت بلتستان",
        "disco.landing.eyebrow": "ڈسکو بل چیکر",
        "disco.card.check": "بل چیک کریں",
        "disco.card.learn": "مزید جانیں",
        "disco.landing.open": "بل چیکر کھولیں",
        "disco.landing.coverage": "علاقہ:",
        "disco.landing.related": "متعلقہ کمپنیاں",
        "refhelp.title": "اپنا حوالہ نمبر تلاش کریں",
        "refhelp.lead": "یہ تینوں نمبر کاغذی بل پر ہی موجود ہوتے ہیں۔ نیچے دیے گئے رنگوں کو اپنے بل کے متعلقہ خانوں سے ملائیں۔",
        "refhelp.mock.duplicate": "ڈپلیکیٹ بل",
        "refhelp.mock.refno": "حوالہ نمبر",
        "refhelp.mock.code": "کوڈ",
        "refhelp.mock.customerid": "کسٹمر آئی ڈی",
        "refhelp.mock.consumer": "صارف کا نام",
        "refhelp.mock.billmonth": "بل کا مہینہ",
        "refhelp.mock.amount": "قابل ادائیگی رقم",
        "refhelp.step1.title": "14 ہندسے",
        "refhelp.step2.title": "U یا R",
        "refhelp.step3.title": "کسٹمر آئی ڈی",
        "refhelp.cta.guide": "مکمل رہنمائی",
        "refhelp.cta.dismiss": "سمجھ گیا",
        "sections.how.eyebrow": "چار مراحل",
        "sections.how.heading": "اپنا آن لائن بجلی کا بل کیسے دیکھیں اور ڈاؤن لوڈ کریں",
        "sections.how.lead": "کاغذی بل سے لائیو ڈپلیکیٹ تک ایک منٹ سے بھی کم وقت میں — نہ دفتر جانا پڑے، نہ لمبی قطار۔",
        "sections.tools.eyebrow": "اوزار اور کیلکولیٹر",
        "sections.tools.heading": "ادائیگی سے پہلے بل کو سمجھیں",
        "sections.tools.heading.before": "ادائیگی سے پہلے",
        "sections.tools.heading.highlight": "بل",
        "sections.tools.heading.after": "کو سمجھیں",
        "sections.tools.lead": "رقم کا اندازہ لگائیں، جانیں کہ پیک ریٹ کب لاگو ہوتے ہیں، اور وہ ٹیرف سلیب دیکھیں جو آپ کی قابلِ ادائیگی رقم طے کرتے ہیں۔",
        "why.heading.before": "کیوں منتخب کریں",
        "why.heading.highlight": "اپنا",
        "why.heading.after": "بلز؟",
        "why.lead": "اپنا بجلی کا بل آن لائن چیک کرنے کا تیز، قابلِ اعتماد اور آسان طریقہ",
        "why.1.title": "فوری نتیجہ",
        "why.1.text": "اپنے بل کی تفصیلات سیکنڈوں میں حاصل کریں، انتظار نہیں۔",
        "why.2.title": "100% محفوظ",
        "why.2.text": "آپ کا ڈیٹا ہمارے پاس محفوظ اور محفوظ ہے۔",
        "why.3.title": "استعمال میں آسان",
        "why.3.text": "اپنا بل چیک کرنے کا سادہ اور صارف دوست طریقہ۔",
        "why.4.title": "24/7 دستیاب",
        "why.4.text": "اپنا بل کسی بھی وقت، کہیں بھی چیک کریں۔",
        "sections.charges.eyebrow": "اپنا بل جانیں",
        "sections.charges.heading": "اپنے بل کو سمجھیں: ٹیکس اور سرچارجز",
        "sections.charges.lead": "بل صرف استعمال شدہ یونٹس کی قیمت سے زیادہ ہوتا ہے۔ یہ مدیں اکثر بلوں پر ظاہر ہوتی ہیں — رقم آپ کے استعمال، زمرے اور مہینے پر منحصر ہوتی ہے، اس لیے انہیں اپنے ڈپلیکیٹ بل سے پڑھیں۔",
        "sections.charges.cta": "ٹیرف کا جائزہ",
        "sections.homefaq.eyebrow": "جوابات",
        "sections.homefaq.heading": "اکثر پوچھے جانے والے سوالات",
        "sections.homefaq.all": "تمام سوالات",
        "latest.viewall": "تمام دیکھیں",
        "latest.eyebrow": "تازہ ترین اپڈیٹس",
        "latest.heading.before": "رہنمائی اور",
        "latest.heading.highlight": "کیریئر",
        "latest.heading": "رہنمائی",
        "latest.lead": "مددگار رہنمائی سے باخبر رہیں اور ہمارے ساتھ کیریئر کے مواقع تلاش کریں۔",
        "latest.lead.guides": "مددگار رہنمائی سے باخبر رہیں۔",
        "latest.readmore": "مزید پڑھیں",
        "latest.guides.heading": "رہنمائی",
        "latest.careers.heading": "کیریئر",
        "result.back": "نئی تلاش",
        "result.print": "بل پرنٹ کریں",
        "result.pay.within": "مقررہ تاریخ تک قابل ادائیگی",
        "result.pay.after": "مقررہ تاریخ کے بعد قابل ادائیگی",
        "result.stat.reference": "حوالہ نمبر",
        "result.stat.customerid": "کسٹمر آئی ڈی",
        "result.stat.billmonth": "بل کا مہینہ",
        "result.stat.duedate": "ادائیگی کی آخری تاریخ",
        "result.stat.units": "استعمال شدہ یونٹس",
        "result.stat.refcode": "حوالہ کوڈ",
        "result.shell.heading": "سرکاری ڈپلیکیٹ بل",
        "result.shell.source": "ماخذ: PITC ڈپلیکیٹ بل پورٹل",
        "result.shell.loading": "سرکاری بل لوڈ ہو رہا ہے۔۔۔",
        "result.action.check": "بل چیک کریں",
        "result.action.findref": "حوالہ نمبر تلاش کریں",
        "result.action.faqs": "عمومی سوالات دیکھیں",
        "result.viewfull": "مکمل بل دیکھیں",
        "footer.faqs": "عمومی سوالات",
        "footer.resources": "وسائل",
        "footer.guides": "رہنمائی",
        "footer.careers": "ملازمتیں",
        "footer.top": "اوپر",
        "ke.cta.open": "K-Electric بل کھولیں",
        "ke.cta.back": "کمپنیوں پر واپس",
        "ke.cta.find": "اکاؤنٹ نمبر تلاش کریں",
        "missing.back": "تلاش پر واپس"
    };

    var STORAGE_KEY = "iwapda-lang";

    /* Checker-form dataset values that bill-checker.js reads live at
       submit time (data-msg-* / data-label-*). They are swapped here so
       validation errors and the submit label follow the language. */
    var FORM_DATASET_MAP = {
        msgNocompany: "checker.msg.nocompany",
        msgShortid: "checker.msg.shortid",
        msgShortref: "checker.msg.shortref",
        msgChecking: "checker.msg.checking",
        labelCheck: "checker.submit",
        labelKe: "checker.submit.ke"
    };

    function currentLang() {
        try {
            // Server-rendered Urdu pages (/ur/...) stay Urdu (AB-18).
            if (document.documentElement.lang === "ur") return "ur";
            var stored = localStorage.getItem(STORAGE_KEY);
            return stored === "ur" ? "ur" : "en";
        } catch (e) {
            return "en";
        }
    }

    /* Swap only text nodes so child elements (icons, carets, inputs)
       survive the swap. The Urdu string replaces the first non-empty
       text node; other text nodes are whitespace in our markup. */
    function setElementText(el, value) {
        var nodes = Array.prototype.filter.call(el.childNodes, function (node) {
            return node.nodeType === 3; /* TEXT_NODE */
        });
        var target = null;
        for (var i = 0; i < nodes.length; i++) {
            if (nodes[i].nodeValue.trim() !== "") {
                target = nodes[i];
                break;
            }
        }
        if (target) {
            target.nodeValue = value;
        } else if (nodes.length > 0) {
            nodes[0].nodeValue = value;
        } else {
            el.textContent = value;
        }
    }

    function captureText(el) {
        var text = "";
        Array.prototype.forEach.call(el.childNodes, function (node) {
            if (node.nodeType === 3) text += node.nodeValue;
        });
        return text.trim() === "" ? el.textContent : text;
    }

    var textEls = [];
    var phEls = [];
    var ariaEls = [];

    Array.prototype.forEach.call(document.querySelectorAll("[data-i18n]"), function (el) {
        textEls.push({ el: el, key: el.getAttribute("data-i18n"), en: captureText(el) });
    });
    Array.prototype.forEach.call(document.querySelectorAll("[data-i18n-ph]"), function (el) {
        phEls.push({ el: el, key: el.getAttribute("data-i18n-ph"), en: el.getAttribute("placeholder") || "" });
    });
    Array.prototype.forEach.call(document.querySelectorAll("[data-i18n-aria]"), function (el) {
        ariaEls.push({ el: el, key: el.getAttribute("data-i18n-aria"), en: el.getAttribute("aria-label") || "" });
    });

    /* Checker form dataset originals (English, as server-rendered). */
    var form = document.getElementById("bill-form");
    var formEn = null;
    var numberInput = document.getElementById("Number");
    var numberEn = null;
    if (form) {
        formEn = {};
        Object.keys(FORM_DATASET_MAP).forEach(function (key) {
            formEn[key] = form.dataset[key] || "";
        });
    }
    if (numberInput) {
        numberEn = {
            placeholderRefno: numberInput.dataset.placeholderRefno || "",
            placeholderAppno: numberInput.dataset.placeholderAppno || ""
        };
    }

    function applyFormDataset(lang) {
        if (!form || !formEn) return;
        Object.keys(FORM_DATASET_MAP).forEach(function (key) {
            var dictKey = FORM_DATASET_MAP[key];
            form.dataset[key] = (lang === "ur" && DICT[dictKey]) ? DICT[dictKey] : formEn[key];
        });
        if (numberInput && numberEn) {
            numberInput.dataset.placeholderRefno =
                (lang === "ur" && DICT["checker.number.placeholder.refno"])
                    ? DICT["checker.number.placeholder.refno"] : numberEn.placeholderRefno;
            numberInput.dataset.placeholderAppno =
                (lang === "ur" && DICT["checker.number.placeholder.appno"])
                    ? DICT["checker.number.placeholder.appno"] : numberEn.placeholderAppno;
            /* Keep the visible placeholder in sync with the current mode. */
            var searchBy = document.getElementById("SearchBy");
            var isAppno = searchBy && searchBy.value === "appno";
            numberInput.placeholder = isAppno
                ? numberInput.dataset.placeholderAppno
                : numberInput.dataset.placeholderRefno;
        }
    }

    function applyLang(lang) {
        if (lang === "ur" && !document.getElementById("nastaliq-font")) {
            var l = document.createElement("link");
            l.rel = "stylesheet"; l.id = "nastaliq-font";
            l.href = "https://fonts.googleapis.com/css2?family=Noto+Nastaliq+Urdu:wght@400;600;700&display=swap";
            document.head.appendChild(l);
        }
        document.documentElement.lang = lang;
        document.documentElement.dir = lang === "ur" ? "rtl" : "ltr";
        textEls.forEach(function (item) {
            if (lang === "ur" && DICT[item.key]) {
                setElementText(item.el, DICT[item.key]);
            } else {
                setElementText(item.el, item.en);
            }
        });
        phEls.forEach(function (item) {
            item.el.setAttribute("placeholder",
                (lang === "ur" && DICT[item.key]) ? DICT[item.key] : item.en);
        });
        ariaEls.forEach(function (item) {
            item.el.setAttribute("aria-label",
                (lang === "ur" && DICT[item.key]) ? DICT[item.key] : item.en);
        });
        applyFormDataset(lang);
        Array.prototype.forEach.call(document.querySelectorAll("[data-setlang]"), function (btn) {
            var on = btn.getAttribute("data-setlang") === lang;
            btn.classList.toggle("is-on", on);
            btn.setAttribute("aria-pressed", on ? "true" : "false");
        });
        /* Let bill-checker.js re-read the (translated) form dataset so
           the submit label follows the language for the current company. */
        if (typeof window.CustomEvent === "function") {
            window.dispatchEvent(new CustomEvent("iwapda:lang-changed"));
        }
    }

    function setLang(lang) {
        if (lang !== "en" && lang !== "ur") lang = "en";
        try {
            localStorage.setItem(STORAGE_KEY, lang);
        } catch (e) { /* storage unavailable — session-only switch */ }
        applyLang(lang);
    }

    /* Public read-only hook for nav.js (drawer toggle aria-labels). */
    window.IWapdaI18n = {
        lang: currentLang,
        ur: function (key) { return DICT[key] || null; }
    };

    Array.prototype.forEach.call(document.querySelectorAll("[data-setlang]"), function (btn) {
        btn.addEventListener("click", function () {
            setLang(btn.getAttribute("data-setlang"));
        });
    });

    applyLang(currentLang());
})();
