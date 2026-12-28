// Browser copy of IncidentWorkflow and the checks in IncidentService.ApplyAsync / AddCommentAsync.
// Tested against the same fixtures/transitions.json as the C# code, which this file never reads.
const STEPS = {
  OPEN: ['acknowledge', 'ACKNOWLEDGED'],
  ACKNOWLEDGED: ['investigate', 'INVESTIGATING'],
  INVESTIGATING: ['resolve', 'RESOLVED'],
  RESOLVED: ['close', 'CLOSED']
};
const ACTIVITY = { acknowledge: 'ACKNOWLEDGED', investigate: 'INVESTIGATION_STARTED', resolve: 'RESOLVED', close: 'CLOSED' };
const MAX_TEXT = 2000, MAX_ACTOR = 64;

export const allowedAction = status => STEPS[status]?.[0] ?? null;
export const isActive = status => status === 'OPEN' || status === 'ACKNOWLEDGED' || status === 'INVESTIGATING';
export const canComment = status => status !== 'CLOSED';

function clean(actor, text) {
  const who = actor?.trim() || 'operator';
  const note = text?.trim() || null;
  if (who.length > MAX_ACTOR) return { error: `The name must be at most ${MAX_ACTOR} characters.` };
  if (note && note.length > MAX_TEXT) return { error: `The note must be at most ${MAX_TEXT} characters.` };
  return { who, note };
}

/** Returns { entry } for the timeline, or { error } with nothing changed. */
export function applyAction(status, action, actor, text) {
  const { error, who, note } = clean(actor, text);
  if (error) return { error };
  if (allowedAction(status) !== action) return { error: `Cannot ${action} an incident that is ${status}.` };
  if (action === 'resolve' && !note) return { error: 'Resolution notes are required to resolve an incident.' };
  return { entry: { activity: ACTIVITY[action], actor: who, from: status, to: STEPS[status][1], comment: note } };
}

export function addComment(status, actor, text) {
  const { error, who, note } = clean(actor, text);
  if (error) return { error };
  if (!note) return { error: 'A comment is required.' };
  if (!canComment(status)) return { error: 'Closed incidents cannot be commented on.' };
  return { entry: { activity: 'COMMENT_ADDED', actor: who, from: null, to: null, comment: note } };
}
