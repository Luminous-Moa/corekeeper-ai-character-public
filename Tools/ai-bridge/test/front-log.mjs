// Keep field order for historical comparisons. An explicit null under the current name wins.
function renameFields(row, rename) {
  return Object.fromEntries(Object.entries(row).map(([key, value]) => {
    const name = rename(key);
    return [name, Object.hasOwn(row, name) ? row[name] : value];
  }));
}

// Leave the captured row intact for replay hashes. query_ms measures the lookup itself.
export function normalizeFrontLog(row) {
  const log = renameFields(row, key => key.replace(/^opus_/, 'query_gen_'));
  if (log.reuse) log.reuse = renameFields(log.reuse, key => key === 'opus' ? 'queries' : key);
  return log;
}
