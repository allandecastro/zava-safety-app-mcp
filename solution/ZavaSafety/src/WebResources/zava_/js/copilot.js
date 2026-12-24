/*
 * Zava Safety: Microsoft 365 Copilot integration for the model-driven app.
 * Web resource zava_/js/copilot.js. Uses only the generally available Xrm.Copilot methods.
 *
 * - Observation form command "Triage with Copilot" (modern command, JavaScript action, always visible on the
 *   observation form): Zava.Copilot.triageWithCopilot(primaryControl) checks that the record is saved, its status
 *   is New and Microsoft 365 Copilot is enabled, and shows a clear message otherwise.
 *   canTriageWithCopilot(primaryControl) is kept for a future visibility rule.
 * - Observation form command "Confirm triage" (modern command, JavaScript action, status New): Zava.Copilot.confirmTriage(
 *   primaryControl) triages from the form without Copilot. It saves pending changes, asks for confirmation, then calls the
 *   same Custom API as the Copilot card (zava_ConfirmTriage) with the Severity, Likelihood, Area and Equipment of the
 *   form, so the same plug-in rules apply (a missing area or equipment is refused by the plug-in). The corrective action
 *   gets the title "Corrective action: <observation title>", editable afterwards. The form is refreshed after a success;
 *   a refusal shows the plug-in message in a dialog.
 * - Observation form command "Close" (modern command, JavaScript action): Zava.Copilot.closeObservation(primaryControl)
 *   closes a Good practice in New (rule OBS-006: a good practice is not triaged). It refuses any other type or status
 *   with a clear message, asks for confirmation, sets the status to Closed and refreshes the form; the plug-in rules
 *   stay the guard and a refusal shows their message.
 * - Custom actions from the Zava widgets (postMessage, eventName 'powerapps.copilot.chat.action'):
 *     Zava.TriageConfirmed { observationId }  refresh the open form of that observation
 *     Zava.OpenObservation { observationId }  open the observation in a side pane
 *   and the built-in MS.PA.CopilotChat.OpenRecord { entity, recordId }: Zava tables in a side pane,
 *   other tables opened as the platform default does (Xrm.Navigation.openForm).
 * - Each action is received through two channels, as in the EPPC time tracker sample:
 *   Xrm.Copilot.addActionHandler and a window.top message listener. The first delivery acts, a second
 *   delivery of the same action within 5 seconds is logged as a duplicate. Every delivery is recorded in
 *   window.top.__zavaCopilotLog (channel, action, result) so tests can tell which channel delivered it.
 * - Only valid GUIDs and Zava tables are accepted; anything else is ignored and logged.
 */
var Zava = window.Zava || {};
Zava.Copilot = (function () {
    "use strict";
    var HOST_EVENT = "powerapps.copilot.chat.action";
    // Set to the id of your published agent (Microsoft 365 admin center, Agents), for example T_<guid>.declarativeAgentPowerApps.
    var AGENT_ID = "<published agent id>";
    var STATUS_NEW = 100000000;
    var STATUS_CLOSED = 100000002;  // zava_observation.zava_status Closed
    var TYPE_GOOD_PRACTICE = 100000003;  // zava_observation.zava_type Good practice
    var ZAVA_TABLES = ["zava_observation", "zava_correctiveaction", "zava_site", "zava_area", "zava_riskmatrix", "zava_riskscale"];
    var GUID = /^\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?$/i;
    var NAME = /^[a-z][a-z0-9_]{1,63}$/;
    var PANE_ID = "zavaCopilotRecord";

    function topWin() { try { return window.top || window; } catch (e) { return window; } }
    function xrm() { var t = topWin(); return (t.Xrm && t.Xrm.Copilot) ? t.Xrm : window.Xrm; }
    // Observation id -> formContext of open observation forms, kept on window.top because the form
    // script and the ribbon script run in different frames, each with its own copy of this library.
    function forms() { var t = topWin(); try { return (t.__zavaCopilotForms = t.__zavaCopilotForms || {}); } catch (e) { return {}; } }
    function cleanId(id) { return String(id || "").replace(/[{}]/g, "").toLowerCase(); }
    function isGuid(v) { return typeof v === "string" && GUID.test(v); }

    function log(entry) {
        var t = topWin();
        entry.at = new Date().toISOString();
        try { (t.__zavaCopilotLog = t.__zavaCopilotLog || []).push(entry); if (t.__zavaCopilotLog.length > 100) t.__zavaCopilotLog.shift(); } catch (e) { /* ignore */ }
        try { console.info("[Zava.Copilot]", JSON.stringify(entry)); } catch (e) { /* ignore */ }
    }

    function copilotEnabled() {
        var x = xrm();
        if (!x || !x.Copilot || typeof x.Copilot.isM365CopilotEnabled !== "function") return Promise.resolve(false);
        try { return Promise.resolve(x.Copilot.isM365CopilotEnabled()).then(function (v) { return v === true; }, function () { return false; }); }
        catch (e) { return Promise.resolve(false); }
    }

    function openInSidePane(entity, id) {
        var t = topWin(); var X = (t.Xrm && t.Xrm.App && t.Xrm.App.sidePanes) ? t.Xrm : window.Xrm;
        var panes = X.App.sidePanes;
        var pane = panes.getPane(PANE_ID);
        var ready = pane ? Promise.resolve(pane) : panes.createPane({ paneId: PANE_ID, title: "Zava Safety", canClose: true, width: 560 });
        return ready.then(function (p) {
            p.select();
            return p.navigate({ pageType: "entityrecord", entityName: entity, entityId: cleanId(id) });
        });
    }

    // Dedupe across the two channels: same action and payload within 5 s acts once.
    function firstDelivery(key) {
        var t = topWin(); var seen; try { seen = (t.__zavaCopilotSeen = t.__zavaCopilotSeen || {}); } catch (e) { seen = {}; }
        var now = Date.now(); var prev = seen[key]; seen[key] = now;
        return !(prev && now - prev < 5000);
    }

    function handle(action, data, channel) {
        data = data || {};
        var id = data.observationId || data.recordId || "";
        var key = action + "|" + cleanId(id) + "|" + (data.entity || "");
        if (!firstDelivery(key)) { log({ channel: channel, action: action, id: cleanId(id), result: "duplicate, ignored" }); return Promise.resolve(); }
        if (action === "Zava.TriageConfirmed" || action === "Zava.OpenObservation") {
            if (!isGuid(id)) { log({ channel: channel, action: action, result: "ignored: observationId is not a GUID" }); return Promise.resolve(); }
            if (action === "Zava.OpenObservation") {
                return openInSidePane("zava_observation", id).then(function () { log({ channel: channel, action: action, id: cleanId(id), result: "opened in side pane" }); },
                    function (e) { log({ channel: channel, action: action, id: cleanId(id), result: "side pane failed: " + (e && e.message) }); });
            }
            var fc = forms()[cleanId(id)];
            if (!fc) { log({ channel: channel, action: action, id: cleanId(id), result: "no open form for this observation" }); return Promise.resolve(); }
            return fc.data.refresh(false).then(function () { log({ channel: channel, action: action, id: cleanId(id), result: "form refreshed" }); },
                function (e) { delete forms()[cleanId(id)]; log({ channel: channel, action: action, id: cleanId(id), result: "refresh failed: " + (e && e.message) }); });
        }
        if (action === "MS.PA.CopilotChat.OpenRecord") {
            var entity = data.entity;
            if (!isGuid(id) || typeof entity !== "string" || !NAME.test(entity)) { log({ channel: channel, action: action, result: "ignored: invalid entity or recordId" }); return Promise.resolve(); }
            if (ZAVA_TABLES.indexOf(entity) >= 0) {
                return openInSidePane(entity, id).then(function () { log({ channel: channel, action: action, entity: entity, id: cleanId(id), result: "opened in side pane" }); });
            }
            // Other tables: same behaviour as the platform default handler.
            return xrm().Navigation.openForm({ entityName: entity, entityId: cleanId(id) }).then(function () { log({ channel: channel, action: action, entity: entity, id: cleanId(id), result: "opened (default behaviour)" }); });
        }
        log({ channel: channel, action: action, result: "ignored: unknown action" });
        return Promise.resolve();
    }

    function register() {
        var t = topWin();
        if (t.__zavaCopilotRegistered) return;
        t.__zavaCopilotRegistered = true;
        var x = xrm();
        if (x && x.Copilot && typeof x.Copilot.addActionHandler === "function") {
            ["Zava.TriageConfirmed", "Zava.OpenObservation"].forEach(function (a) {
                x.Copilot.addActionHandler(a, function (d) { return handle(a, d, "addActionHandler"); }).then(null, function (e) { log({ action: a, result: "addActionHandler failed: " + (e && e.message) }); });
            });
            Promise.resolve(x.Copilot.removeDefaultActionHandlers("MS.PA.CopilotChat.OpenRecord")).then(function () {
                return x.Copilot.addActionHandler("MS.PA.CopilotChat.OpenRecord", function (d) { return handle("MS.PA.CopilotChat.OpenRecord", d, "addActionHandler"); });
            }).then(null, function (e) {
                log({ action: "MS.PA.CopilotChat.OpenRecord", result: "custom handler not set, defaults restored: " + (e && e.message) });
                try { x.Copilot.addDefaultActionHandlers("MS.PA.CopilotChat.OpenRecord"); } catch (e2) { /* ignore */ }
            });
        }
        t.addEventListener("message", function (e) {
            var d = e && e.data;
            if (!d || typeof d !== "object" || d.eventName !== HOST_EVENT) return;
            if (d.action !== "Zava.TriageConfirmed" && d.action !== "Zava.OpenObservation") {
                if (typeof d.action === "string" && d.action.indexOf("Zava.") === 0) log({ channel: "message", action: d.action, result: "ignored: unknown action" });
                return; // other actions (MS.PA.*) are left to addActionHandler
            }
            handle(d.action, d.actionData, "message");
        });
        log({ result: "handlers registered" });
    }

    // Observation main form OnLoad (pass the execution context).
    function onObservationLoad(executionContext) {
        var fc = executionContext.getFormContext();
        var id = cleanId(fc.data.entity.getId());
        if (id) forms()[id] = fc;
        register();
    }

    // Enable rule of "Triage with Copilot" (CrmParameter PrimaryControl).
    function canTriageWithCopilot(primaryControl) {
        register();
        var a = primaryControl && primaryControl.getAttribute && primaryControl.getAttribute("zava_status");
        if (!a || a.getValue() !== STATUS_NEW || !primaryControl.data.entity.getId()) { log({ action: "canTriageWithCopilot", result: false, reason: a ? "status not New or unsaved" : "no zava_status on primaryControl" }); return Promise.resolve(false); }
        return copilotEnabled().then(function (v) { log({ action: "canTriageWithCopilot", result: v }); return v; });
    }

    // Command "Triage with Copilot" (CrmParameter PrimaryControl).
    function alertText(text) { return xrm().Navigation.openAlertDialog({ title: "Triage with Copilot", text: text }); }

    function triageWithCopilot(primaryControl) {
        register();
        var x = xrm();
        var id = cleanId(primaryControl && primaryControl.data && primaryControl.data.entity.getId());
        var status = primaryControl && primaryControl.getAttribute && primaryControl.getAttribute("zava_status");
        if (!isGuid(id)) { log({ action: "triageWithCopilot", result: "refused: record not saved" }); return alertText("Save the observation first, then ask Copilot to triage it."); }
        if (!status || status.getValue() !== STATUS_NEW) {
            log({ action: "triageWithCopilot", id: id, result: "refused: status is not New" });
            return alertText("Only a New observation can be triaged. This one is " + ((status && status.getText()) || "not New") + ".");
        }
        var title = primaryControl.getAttribute("zava_name").getValue() || "";
        var prompt = "Triage the safety observation \"" + title + "\" (record id " + id + ").";
        return copilotEnabled().then(function (enabled) {
            if (!enabled) {
                log({ action: "triageWithCopilot", id: id, result: "refused: Microsoft 365 Copilot not available" });
                return alertText("Microsoft 365 Copilot is not available in this app for you. Use the Triage tab of the form instead.");
            }
            return triage();
        });
        function triage() { return Promise.resolve(x.Copilot.openM365CopilotPanel()).then(function () {
            return x.Copilot.getCurrentAgent();
        }).then(function (agent) {
            log({ action: "triageWithCopilot", getCurrentAgent: agent === undefined ? "undefined" : agent });
            return x.Copilot.sendPromptToM365Copilot(prompt, { gptId: AGENT_ID, autoSubmit: true });
        }).then(function () {
            log({ action: "triageWithCopilot", id: id, result: "prompt sent" });
        }, function (e) {
            log({ action: "triageWithCopilot", id: id, result: "failed: " + (e && e.message) });
            return alertText("Copilot could not be opened: " + ((e && e.message) || "unknown error"));
        }); }
    }

    // Command "Confirm triage" (CrmParameter PrimaryControl): triage from the form, same Custom API as the card.
    function confirmDialog(title, text, label) { return xrm().Navigation.openConfirmDialog({ title: title, text: text, confirmButtonLabel: label || "Confirm triage", cancelButtonLabel: "Cancel" }); }
    function errorText(e) {
        var m = (e && (e.message || (e.raw && e.raw.message))) || "Unknown error";
        return String(m).replace(/^ZAVA-REJECT:?\s*/, "");
    }

    function confirmTriage(primaryControl) {
        var fc = primaryControl;
        var X = xrm();
        var title = "Confirm triage";
        var alertT = function (text) { return X.Navigation.openAlertDialog({ title: title, text: text }); };
        var id = cleanId(fc && fc.data && fc.data.entity.getId());
        var status = fc && fc.getAttribute && fc.getAttribute("zava_status");
        if (!isGuid(id)) { log({ action: "confirmTriage", result: "refused: record not saved" }); return alertT("Save the observation first."); }
        if (!status || status.getValue() !== STATUS_NEW) {
            log({ action: "confirmTriage", id: id, result: "refused: status is not New" });
            return alertT("Only a New observation can be triaged. This one is " + ((status && status.getText()) || "not New") + ".");
        }
        var sev = fc.getAttribute("zava_severity").getValue();
        var lik = fc.getAttribute("zava_likelihood").getValue();
        if (sev === null || lik === null) {
            log({ action: "confirmTriage", id: id, result: "refused: severity or likelihood empty" });
            return alertT("Set the Severity and the Likelihood on the Triage tab first.");
        }
        var area = fc.getAttribute("zava_area").getValue();
        var equipment = fc.getAttribute("zava_equipment").getText() || "";
        var name = fc.getAttribute("zava_name").getValue() || "";
        var actionTitle = ("Corrective action: " + name).slice(0, 200);
        var saved = fc.data.entity.getIsDirty() ? fc.data.save() : Promise.resolve();
        return Promise.resolve(saved).then(function () {
            return confirmDialog(title, "Triage \"" + name + "\" with severity " + sev + " and likelihood " + lik +
                "? The risk level and due date come from the risk matrix, and a corrective action \"" + actionTitle +
                "\" is created for the site HSE lead.");
        }).then(function (r) {
            if (!r || !r.confirmed) { log({ action: "confirmTriage", id: id, result: "cancelled" }); return; }
            var req = {
                ObservationId: id, Severity: sev, Likelihood: lik, ActionTitle: actionTitle,
                AreaId: area && area.length ? cleanId(area[0].id) : "", Equipment: equipment,
                getMetadata: function () {
                    var s = function (n) { return { typeName: "Edm.String", structuralProperty: 1 }; };
                    var i = { typeName: "Edm.Int32", structuralProperty: 1 };
                    return { boundParameter: null, operationType: 0, operationName: "zava_ConfirmTriage",
                        parameterTypes: { ObservationId: s(), Severity: i, Likelihood: i, ActionTitle: s(), AreaId: s(), Equipment: s() } };
                }
            };
            return X.WebApi.online.execute(req).then(function (resp) { return resp.json(); }).then(function (out) {
                log({ action: "confirmTriage", id: id, result: "triaged", risk: out.RiskLevel, due: out.DueDate });
                return fc.data.refresh(false).then(function () {
                    var due = out.DueDate ? String(out.DueDate).slice(0, 10) : "";
                    return alertT("Triage confirmed. Risk " + out.RiskLevel + ", corrective action due " + due + ". Status: " + out.Status + ".");
                });
            }, function (e) {
                log({ action: "confirmTriage", id: id, result: "refused: " + errorText(e) });
                return alertT(errorText(e));
            });
        }, function (e) {
            log({ action: "confirmTriage", id: id, result: "save failed: " + errorText(e) });
        });
    }

    // Command "Close" (CrmParameter PrimaryControl): closes a Good practice in New without triage (rule OBS-006).
    // The script only checks what the form shows; the plug-in rules stay the guard (OBS-005: no Closed observation
    // with an open corrective action), and a refusal shows the plug-in message.
    function closeObservation(primaryControl) {
        var fc = primaryControl;
        var X = xrm();
        var title = "Close";
        var alertT = function (text) { return X.Navigation.openAlertDialog({ title: title, text: text }); };
        var id = cleanId(fc && fc.data && fc.data.entity.getId());
        var status = fc && fc.getAttribute && fc.getAttribute("zava_status");
        var type = fc && fc.getAttribute && fc.getAttribute("zava_type");
        if (!isGuid(id)) { log({ action: "closeObservation", result: "refused: record not saved" }); return alertT("Save the observation first."); }
        if (!type || type.getValue() !== TYPE_GOOD_PRACTICE) {
            log({ action: "closeObservation", id: id, result: "refused: not a Good practice" });
            return alertT("Only a Good practice is closed directly. Other observations are triaged, and close when their last corrective action is done.");
        }
        if (!status || status.getValue() !== STATUS_NEW) {
            log({ action: "closeObservation", id: id, result: "refused: status is not New" });
            return alertT("Only a New observation can be closed with this command. This one is " + ((status && status.getText()) || "not New") + ".");
        }
        var name = fc.getAttribute("zava_name").getValue() || "";
        var saved = fc.data.entity.getIsDirty() ? fc.data.save() : Promise.resolve();
        return Promise.resolve(saved).then(function () {
            return confirmDialog(title, "Close the good practice \"" + name + "\" as acknowledged? It is not triaged and gets no corrective action.", "Close");
        }).then(function (r) {
            if (!r || !r.confirmed) { log({ action: "closeObservation", id: id, result: "cancelled" }); return; }
            return X.WebApi.updateRecord("zava_observation", id, { zava_status: STATUS_CLOSED }).then(function () {
                log({ action: "closeObservation", id: id, result: "closed" });
                return fc.data.refresh(false).then(function () { return alertT("Good practice closed. Status: Closed."); });
            }, function (e) {
                log({ action: "closeObservation", id: id, result: "refused: " + errorText(e) });
                return alertT(errorText(e));
            });
        }, function (e) {
            log({ action: "closeObservation", id: id, result: "save failed: " + errorText(e) });
        });
    }

    return {
        onObservationLoad: onObservationLoad,
        confirmTriage: confirmTriage,
        closeObservation: closeObservation,
        canTriageWithCopilot: canTriageWithCopilot,
        triageWithCopilot: triageWithCopilot,
        register: register,
        _handle: handle
    };
})();
