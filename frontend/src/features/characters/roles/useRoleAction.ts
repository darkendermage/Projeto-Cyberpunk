import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { characterApi, characterKeys, problemMessage, useStoreCharacter } from '../../../api/characters';
import type { CharacterDetail, RoleActionResponse } from '../../../api/characterTypes';
import { useToast } from '../../../state/ToastContext';
import { tv } from '../../../i18n';
import { useSheetRoll } from '../sheetRoll';

/**
 * Sends a Role Ability command with the cached version, stores the new sheet and toasts the roll. In the table popup
 * (a SheetRollContext exists) rolls also go to the table chat.
 */
export function useRoleAction(detail: CharacterDetail) {
  const client = useQueryClient();
  const store = useStoreCharacter();
  const toast = useToast();
  const toTable = useSheetRoll() != null;
  const [busy, setBusy] = useState(false);

  const run = async (path: string, body: Record<string, unknown> = {}, success?: string): Promise<RoleActionResponse | null> => {
    setBusy(true);
    try {
      const version = client.getQueryData<CharacterDetail>(characterKeys.detail(detail.id))?.version ?? detail.version;
      const r = await characterApi.role(detail.id, path, { ...body, version, toTable });
      store(r.character);
      r.character.notices.forEach((n) => toast.notify(n, 'info'));
      if (r.result) toast.notify(`${tv(r.result.label)}: ${tv(r.result.text)}`, r.result.success ? 'success' : 'info');
      else if (success) toast.notify(success);
      return r;
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
      return null;
    } finally {
      setBusy(false);
    }
  };
  return { run, busy, toTable };
}
