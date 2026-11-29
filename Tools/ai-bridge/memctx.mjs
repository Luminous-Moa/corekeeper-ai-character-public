// Public replay contexts retain the supplied index and the per-member file fields.
import { context as decisionContext, createMemoryOpener as createDecisionOpener } from './memory.mjs';
import { viewForCall } from './select-retrieve.mjs';

function replayContext({ dir, world, member, ...decision }) {
  const { store } = decision, { seen, held } = store.known();
  return { dir, world, member, idx: store.index, ...decision, mem: store.mem(), bases: store.bases(),
    known: seen ? { seen, held } : null };
}

export const context = options => decisionContext(options, replayContext);
export const createMemoryOpener = () => createDecisionOpener(viewForCall, replayContext);
export const openMemory = createMemoryOpener();
