// Minimal stand-ins for the browser APIs the reused Calendarium modules expect.
// Data files and translations are bundled modules; network goes through XHR.
import DATA from "./gen/data.mjs";
import MESSAGES from "./gen/messages.mjs";

let lang = "en";
export function setLang(l) { lang = MESSAGES[l] ? l : "en"; }

function response(status, body) {
    const text = typeof body === "string" ? body : JSON.stringify(body);
    return {
        ok: status === 200,
        status: status,
        text: () => Promise.resolve(text),
        json: () => Promise.resolve(typeof body === "string" ? JSON.parse(body) : body)
    };
}

export function fetch(url, init) {
    if (url in DATA) return Promise.resolve(response(200, DATA[url]));
    if (!/^https:\/\//.test(url)) return Promise.resolve(response(404, "null"));
    return new Promise((resolve, reject) => {
        const xhr = new XMLHttpRequest();
        xhr.open("GET", url);
        const headers = (init && init.headers) || {};
        for (const k in headers) xhr.setRequestHeader(k, headers[k]);
        xhr.onreadystatechange = () => {
            if (xhr.readyState !== XMLHttpRequest.DONE) return;
            if (xhr.status) resolve(response(xhr.status, xhr.responseText));
            else reject(new Error("network error"));
        };
        xhr.send();
    });
}

export const browser = {
    runtime: { getURL: (p) => p },
    i18n: { getMessage: (key) => (MESSAGES[lang] && MESSAGES[lang][key]) || "" }
};
