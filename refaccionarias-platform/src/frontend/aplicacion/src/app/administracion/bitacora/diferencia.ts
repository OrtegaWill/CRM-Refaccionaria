/** Una fila de la diferencia de un registro de bitácora: el campo, lo que valía y lo que vale. */
export interface FilaDeDiferencia {
  readonly campo: string;
  readonly antes: string;
  readonly despues: string;
  readonly cambio: 'agregado' | 'quitado' | 'modificado';
}

/** Un valor del JSON de la bitácora para mostrarlo; los objetos van como JSON compacto. */
export function textoDeValorDeBitacora(valor: unknown): string {
  if (valor === null) return 'null';
  if (valor === undefined) return '—';
  if (typeof valor === 'string') return valor;
  return JSON.stringify(valor);
}

/**
 * La diferencia entre los valores anteriores y los nuevos de un registro (SPEC-CORE-002 §5.1: solo
 * traen los campos que cambiaron). Un campo solo en los nuevos es «agregado»; solo en los anteriores,
 * «quitado»; en los dos, «modificado». Orden alfabético.
 */
export function calcularDiferencia(
  anteriores: Readonly<Record<string, unknown>> | null | undefined,
  nuevos: Readonly<Record<string, unknown>> | null | undefined,
): FilaDeDiferencia[] {
  const a = anteriores ?? {};
  const n = nuevos ?? {};
  const campos = [...new Set([...Object.keys(a), ...Object.keys(n)])].sort((x, y) =>
    x.localeCompare(y, 'es'),
  );
  return campos.map((campo) => {
    const enA = campo in a;
    const enN = campo in n;
    return {
      campo,
      antes: enA ? textoDeValorDeBitacora(a[campo]) : '—',
      despues: enN ? textoDeValorDeBitacora(n[campo]) : '—',
      cambio: enA && enN ? 'modificado' : enN ? 'agregado' : 'quitado',
    };
  });
}
