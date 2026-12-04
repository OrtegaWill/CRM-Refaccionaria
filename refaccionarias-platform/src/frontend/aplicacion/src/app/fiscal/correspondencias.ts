import type { CatalogoServicio } from '@nucleo/catalogo';
import type {
  ErrorDeApi,
  FiscalServicio,
  FormaPagoFiscal,
  ImpuestoFiscal,
  OrigenDeFormaDePago,
  ResultadoApi,
  UnidadFiscal,
} from '@nucleo/fiscal';
import type { PosServicio } from '@nucleo/pos';

export type TipoDeCorrespondencia = 'unidades' | 'impuestos' | 'formas';

/** Una fila: algo del negocio y su equivalente en el SAT, si ya se capturó. */
export type Fila =
  | {
      readonly tipo: 'unidades';
      id: string;
      origen: string;
      unidadClave: string;
      actual: UnidadFiscal | null;
    }
  | {
      readonly tipo: 'impuestos';
      id: string;
      origen: string;
      impuestoClave: string;
      tasa: number;
      actual: ImpuestoFiscal | null;
    }
  | {
      readonly tipo: 'formas';
      id: string;
      origen: string;
      origenDePago: OrigenDeFormaDePago;
      formaClave: string;
      actual: FormaPagoFiscal | null;
    };

export function resumenDe(f: Fila): string | null {
  switch (f.tipo) {
    case 'unidades':
      return f.actual ? f.actual.claveUnidad : null;
    case 'impuestos': {
      const a = f.actual;
      if (!a) return null;
      const cuota = a.tasaOCuota ?? null;
      return `${a.impuestoSat}, ${a.tipoFactor}${cuota === null ? '' : `, ${cuota}`}`;
    }
    default:
      return f.actual ? f.actual.claveSat : null;
  }
}

export interface Carga {
  readonly filas: readonly Fila[];
  /** No se pudo leer lo del negocio (por ejemplo, sin permiso en ese módulo): solo se ve lo ya capturado. */
  readonly errorDeOrigen: ErrorDeApi | null;
}

export type ResultadoDeCarga = ResultadoApi<Carga>;

/** Junta lo que el negocio tiene (CAT y CORE) con lo capturado en FIS. No se inventa ninguna fila. */
export async function cargarFilas(
  tipo: TipoDeCorrespondencia,
  api: FiscalServicio,
  cat: CatalogoServicio,
  pos: PosServicio,
): Promise<ResultadoDeCarga> {
  const filas = new Map<string, Fila>();
  if (tipo === 'unidades') {
    const [propias, origen] = await Promise.all([
      api.listarUnidades(),
      cat.listarClasificacion('unidades', { pagina: 1, tamano: 200, activo: true }),
    ]);
    if (!propias.ok) return propias;
    if (origen.ok) {
      for (const u of origen.valor.datos) {
        filas.set(u.clave, {
          tipo,
          id: u.clave,
          origen: `${u.clave} ${u.nombre}`,
          unidadClave: u.clave,
          actual: null,
        });
      }
    }
    for (const a of propias.valor.datos) {
      const base = filas.get(a.unidadClave);
      filas.set(a.unidadClave, {
        tipo,
        id: a.unidadClave,
        origen: base?.origen ?? a.unidadClave,
        unidadClave: a.unidadClave,
        actual: a,
      });
    }
    return cargado(filas, origen.ok ? null : origen.error);
  }
  if (tipo === 'impuestos') {
    const [propias, origen] = await Promise.all([
      api.listarImpuestos(),
      cat.listarImpuestos({ pagina: 1, tamano: 200, activo: true }),
    ]);
    if (!propias.ok) return propias;
    const llave = (clave: string, tasa: number) => `${clave}|${tasa}`;
    if (origen.ok) {
      for (const i of origen.valor.datos) {
        const id = llave(i.clave, i.tasa);
        filas.set(id, {
          tipo,
          id,
          origen: `${i.clave} ${i.nombre} (tasa ${i.tasa})`,
          impuestoClave: i.clave,
          tasa: i.tasa,
          actual: null,
        });
      }
    }
    for (const a of propias.valor.datos) {
      const id = llave(a.impuestoClave, a.tasa);
      filas.set(id, {
        tipo,
        id,
        origen: filas.get(id)?.origen ?? `${a.impuestoClave} (tasa ${a.tasa})`,
        impuestoClave: a.impuestoClave,
        tasa: a.tasa,
        actual: a,
      });
    }
    return cargado(filas, origen.ok ? null : origen.error);
  }
  const [propias, origen] = await Promise.all([api.listarFormasDePago(), pos.listarFormasDePago()]);
  if (!propias.ok) return propias;
  const poner = (origenDePago: OrigenDeFormaDePago, formaClave: string, texto: string) => {
    const id = `${origenDePago}|${formaClave}`;
    filas.set(id, { tipo: 'formas', id, origen: texto, origenDePago, formaClave, actual: null });
  };
  if (origen.ok)
    for (const f of origen.valor) poner('forma', f.clave, `${f.clave} ${f.descripcion}`);
  poner('saldoFavor', '', 'Saldo a favor');
  poner('anticipo', '', 'Anticipo');
  for (const a of propias.valor.datos) {
    const id = `${a.origen}|${a.formaClave}`;
    filas.set(id, {
      tipo: 'formas',
      id,
      origen: filas.get(id)?.origen ?? a.formaClave,
      origenDePago: a.origen,
      formaClave: a.formaClave,
      actual: a,
    });
  }
  return cargado(filas, origen.ok ? null : origen.error);
}

function cargado(filas: Map<string, Fila>, errorDeOrigen: ErrorDeApi | null): ResultadoDeCarga {
  return { ok: true, valor: { filas: [...filas.values()], errorDeOrigen } };
}
