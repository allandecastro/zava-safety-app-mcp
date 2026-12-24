// MCP names of the Zava Safety tools on the app MCP server (the wizard adds a random suffix to each name).
// Model-facing tools carry a widget; "widget only" tools are created with "Widgets only" in the tool wizard and are
// called by the widgets with callServerTool.
export const TOOLS = {
  // Triage card
  prepareTriage: 'zava_safety_zava_preparetriageproposal_ni77vx',
  confirmTriage: 'zava_safety_zava_confirmtriage_b6hppj',
  triageCardDetails: 'zava_safety_zava_gettriagecarddetails_6lfhfr',
  // Report observation
  prepareReport: 'zava_safety_zava_prepareobservationreport_1v8zef',
  reportObservation: 'zava_safety_zava_reportobservation_vhcz1x',
  reportFormOptions: 'zava_safety_zava_getreportformoptions_xxlu94',
  // My corrective actions
  myActions: 'zava_safety_zava_getmycorrectiveactions_ci11in',
  myActionDetails: 'zava_safety_zava_getmycorrectiveactiondetails_pu7giy',
  completeAction: 'zava_safety_zava_completecorrectiveaction_vw7zwb',
};
