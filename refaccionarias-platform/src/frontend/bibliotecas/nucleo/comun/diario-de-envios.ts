import { personaDeLaSesion } from '../sesion/sesion.servicio';
import { uuidV7 } from './identificadores';
import { CandadosLike, Pestana, crearPestana } from './pestana';

/**
 * Diario local de envíos sin respuesta (IT-038, sacado del diario de cobros de IT-033; SPEC-POS-001 §5.1 y SPEC-COM-001,
 * «Si se pierde la respuesta»). Antes de enviar algo que mueve dinero o inventario, la terminal anota la clave de
 * idempotencia y los identificadores de lo que envía: **solo identificadores**, ningún importe, cantidad, producto, cliente,
 * proveedor ni dato de tarjeta, y jamás un token. Es lo que permite, después de recargar o de reiniciar el equipo,
 * preguntar al servidor si quedó registrado en lugar de enviarlo otra vez.
 *
 * Es la única excepción de `herramientas/almacenamiento.mjs` además del tema y la identidad de la PC: cada módulo (cobros,
 * compras y lo que venga) usa `crearDiario` con su propia clave de almacenamiento y no toca el navegador por su cuenta.
 * Las entradas son de quien las escribió: otra persona no las ve ni las usa. Quien llama nombra al dueño con el texto de
 * su sesión (`usuarioId`); el diario guarda aparte (`<clave de almacén>.duenos`, por `Idempotency-Key`) el identificador
 * que devolvió el servidor, y este manda. La entrada guardada no cambia de forma, y las anteriores, sin identificador, se
 * reconocen por el texto sin distinguir mayúsculas, como el servidor (IT-347).
 *
 * **Varias pestañas.** Cada pestaña tiene un `dueno` que **sobrevive a recargarla** (ver `pestana.ts`) y refresca el `latido`
 * de lo que tiene en curso. Una entrada con dueño distinto y latido reciente es de otra pestaña viva: esta no la consulta,
 * no la toma y no la borra (un 404 de la consulta, mientras la otra pestaña aún envía, no dice que no exista). Si la otra
 * pestaña muere, su latido se vence y cualquiera puede recuperar la entrada.
 */

/** Lo que tiene toda entrada, sea de cobros, de compras o de lo que venga. */
export interface EntradaBase {
  readonly usuarioId: string;
  /** La `Idempotency-Key` con la que salió el envío. */
  readonly clave: string;
  /** La pestaña que lo tiene en curso. */
  readonly dueno: string;
  /** La última vez que su dueño lo dio por vivo (milisegundos). También es la antigüedad de la entrada. */
  readonly latido: number;
  /**
   * Cuándo salió el envío por primera vez (milisegundos). Ni el latido ni `tomar` lo renuevan: de aquí se cuenta la
   * vigencia de la clave y la antigüedad de la entrada (N1). Al anotar falta (el latido es el envío); se fija una sola
   * vez, con el latido guardado, la primera vez que se renueva o se toma. Lo mismo vale para las entradas de antes.
   */
  readonly enviadoEn?: number;
}

/** Desde cuándo cuenta la edad de la entrada: su primer envío, o su latido guardado si es de antes de `enviadoEn`. */
export const enviadoEnDe = (e: Pick<EntradaBase, 'latido' | 'enviadoEn'>): number =>
  e.enviadoEn ?? e.latido;

/**
 * Cuánto sin latido para considerar muerta a la pestaña dueña. El latido se refresca cada 5 s, pero un navegador limita los
 * temporizadores de una pestaña en segundo plano a uno por minuto: la vigencia tolera tres de esos retrasos.
 */
export const VIGENCIA_DEL_LATIDO_MS = 180_000;
export const INTERVALO_DEL_LATIDO_MS = 5_000;
/** Una entrada más vieja que esto se borra, sea de quien sea: la clave de idempotencia ya caducó (T8). */
export const ANTIGUEDAD_MAXIMA_MS = 7 * 24 * 3_600_000;

export const esTexto = (v: unknown, max: number): v is string =>
  typeof v === 'string' && v.length > 0 && v.length <= max;

function candados() {
  try {
    return (globalThis.navigator as unknown as { locks?: CandadosLike } | undefined)?.locks ?? null;
  } catch {
    return null;
  }
}

function almacenDeSesion() {
  try {
    return globalThis.sessionStorage ?? null;
  } catch {
    return null;
  }
}

function almacen() {
  try {
    return globalThis.localStorage ?? null;
  } catch {
    return null;
  }
}

/**
 * Esta pestaña: su dueño sobrevive a recargarla y no se hereda al duplicarla (ver `pestana.ts`). Es la misma para todos los
 * diarios. Se crea la primera vez que hace falta, no al cargar el módulo: nada se escribe en el navegador hasta que hay un
 * envío de por medio.
 */
let pestana: Pestana | null = null;
function laPestana(): Pestana {
  return (pestana ??= crearPestana({
    sesion: almacenDeSesion(),
    compartido: almacen(),
    candados: candados(),
    ahora: () => Date.now(),
    nuevoId: uuidV7,
    alDescargar: (f) => globalThis.addEventListener?.('pagehide', f),
  }));
}
export const duenoDeEstaPestana = (): string => laPestana().dueno();
/** Ya se sabe cuál es el dueño de esta pestaña (si era un duplicado, ya tiene el suyo). */
export const pestanaLista = (): Promise<void> => laPestana().lista;
/** ¿Sigue viva la pestaña de ese dueño? Con Web Locks lo dice el candado; sin ellos, `null`. */
export const pestanaViva = (dueno: string): Promise<boolean | null> => laPestana().vivaDe(dueno);
/** Caracteres que debe poder escribir el navegador para dar el diario por disponible. */
const ESPACIO_DE_PRUEBA = 2048;

/** Solo para pruebas: otra identidad de pestaña. Devuelve la anterior para restaurarla. */
export function usarPestana(p: Pestana): Pestana {
  const anterior = laPestana();
  pestana = p;
  return anterior;
}

export interface OpcionesDeDiario<E extends EntradaBase> {
  /** La clave de `localStorage` de este diario (por ejemplo `pos.diario-de-cobros`). */
  readonly claveDeAlmacen: string;
  /** El identificador de lo que se envía: una entrada por identificador. */
  readonly idDe: (e: E) => string;
  /** ¿Los campos propios de este diario son del tipo y del tamaño que deben? */
  readonly validar: (x: Record<string, unknown>) => boolean;
}

export interface DiarioDeEnvios<E extends EntradaBase> {
  /** ¿Se puede escribir el diario? Se pregunta ANTES de enviar: sin diario, una respuesta perdida no se recupera al recargar. */
  disponible(): boolean;
  /** Anota (o actualiza) el envío, a nombre de esta pestaña, antes de salir. Devuelve si pudo escribir. */
  anotar(e: Omit<E, 'dueno' | 'latido'>, ahora?: number): boolean;
  /** Esta pestaña sigue con el envío en curso: refresca su latido. */
  renovarLatido(id: string, ahora?: number): void;
  /** Lo que `usuarioId` dejó sin resolver y esta pestaña puede recuperar: propio o de una pestaña que ya no da señales. */
  sinResolver(usuarioId: string, ahora?: number, donde?: (e: E) => boolean): readonly E[];
  /** Lo de `usuarioId` que sigue teniendo en curso OTRA pestaña viva: esta no lo toca. */
  deOtraPestana(usuarioId: string, ahora?: number, donde?: (e: E) => boolean): readonly E[];
  /** Todo lo sin resolver de `usuarioId`, de cualquier pestaña. */
  pendientesDe(usuarioId: string, ahora?: number, donde?: (e: E) => boolean): readonly E[];
  /**
   * Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). `abandonada` es que ya se sabe, por
   * Web Locks (`pestanaViva`), que el dueño murió aunque su latido sea reciente.
   */
  tomar(id: string, ahora?: number, abandonada?: boolean): boolean;
  /** Quedó resuelto (registrado o confirmado como no registrado): se borra, pero solo si es de esta pestaña. */
  resolver(id: string, ahora?: number): void;
}

/** La entrada y, si se anotó con sesión, quién es su dueño para el servidor. Quien consulta no lo ve. */
type Guardada<E> = E & { readonly duenoId?: string };

/** El servidor no distingue mayúsculas en el nombre de acceso. */
const mismoNombre = (a: string, b: string): boolean => a.toLowerCase() === b.toLowerCase();

/** El identificador del servidor de quien se nombra, si es la persona de la sesión. */
function idDelServidor(usuarioId: string): string | undefined {
  const p = personaDeLaSesion();
  return p && mismoNombre(p.nombreAcceso, usuarioId) ? p.usuarioId : undefined;
}

/** La entrada tal como se guarda y se entrega: sin el identificador del dueño. */
function sinDueno<E>(guardada: Guardada<E>): E {
  const e = { ...guardada };
  delete (e as { duenoId?: string }).duenoId;
  return e;
}

export function crearDiario<E extends EntradaBase>(o: OpcionesDeDiario<E>): DiarioDeEnvios<E> {
  /** Una entrada solo si cada campo es del tipo y del tamaño que debe: un diario dañado o manipulado no se interpreta. */
  const esValida = (e: unknown): e is E => {
    const x = e as Record<string, unknown> | null;
    return (
      typeof x === 'object' &&
      x !== null &&
      esTexto(x['usuarioId'], 100) &&
      esTexto(x['clave'], 64) &&
      esTexto(x['dueno'], 64) &&
      typeof x['latido'] === 'number' &&
      Number.isFinite(x['latido']) &&
      (x['enviadoEn'] === undefined ||
        (typeof x['enviadoEn'] === 'number' && Number.isFinite(x['enviadoEn']))) &&
      o.validar(x)
    );
  };

  const claveDeDuenos = `${o.claveDeAlmacen}.duenos`;

  /** `Idempotency-Key` → identificador del dueño. Si está dañado se ignora: queda el reconocimiento por texto. */
  function leerDuenos(): Map<string, string> {
    try {
      const v: unknown = JSON.parse(almacen()?.getItem(claveDeDuenos) ?? '{}');
      return new Map(
        Object.entries((v ?? {}) as Record<string, unknown>).filter(
          (par): par is [string, string] => esTexto(par[1], 100),
        ),
      );
    } catch {
      return new Map();
    }
  }

  function leer(ahora: number): Guardada<E>[] {
    try {
      const crudo = almacen()?.getItem(o.claveDeAlmacen);
      const v: unknown = crudo ? JSON.parse(crudo) : [];
      if (!Array.isArray(v)) return [];
      // Lo inválido se ignora y lo viejo (de cualquier persona) se descarta por antigüedad.
      const duenos = leerDuenos();
      return v
        .filter(esValida)
        .filter((e) => ahora - enviadoEnDe(e) <= ANTIGUEDAD_MAXIMA_MS)
        .map((e) => {
          const duenoId = duenos.get(e.clave);
          return duenoId ? { ...e, duenoId } : e;
        });
    } catch {
      return [];
    }
  }

  function escribir(entradas: readonly Guardada<E>[]): boolean {
    try {
      const a = almacen();
      if (!a) return false;
      if (entradas.length === 0) a.removeItem(o.claveDeAlmacen);
      else a.setItem(o.claveDeAlmacen, JSON.stringify(entradas.map(sinDueno)));
      escribirDuenos(entradas);
      return true;
    } catch {
      return false;
    }
  }

  /** Solo quedan los dueños de lo que sigue en el diario. Si no cabe, la entrada ya está escrita y vale el texto. */
  function escribirDuenos(entradas: readonly Guardada<E>[]): void {
    try {
      const pares = entradas.flatMap((e) => (e.duenoId ? [[e.clave, e.duenoId]] : []));
      if (pares.length === 0) almacen()?.removeItem(claveDeDuenos);
      else almacen()?.setItem(claveDeDuenos, JSON.stringify(Object.fromEntries(pares)));
    } catch {
      // Sin sitio o sin almacén: no impide el envío.
    }
  }

  const deOtraViva = (e: E, ahora: number): boolean =>
    e.dueno !== duenoDeEstaPestana() && ahora - e.latido < VIGENCIA_DEL_LATIDO_MS;

  /** Lo que es de `usuarioId`, devuelto con el texto con que se le nombra: así quien llama puede compararlo. */
  function delDueno(usuarioId: string, ahora: number, donde: (e: E) => boolean): E[] {
    const id = idDelServidor(usuarioId);
    return leer(ahora)
      .filter((e) =>
        id !== undefined && e.duenoId !== undefined
          ? e.duenoId === id
          : mismoNombre(e.usuarioId, usuarioId),
      )
      .map((e) => ({ ...sinDueno(e), usuarioId }))
      .filter(donde);
  }

  return {
    disponible() {
      try {
        const a = almacen();
        if (!a) return false;
        const prueba = `${o.claveDeAlmacen}.prueba`;
        // Un byte puede caber donde una anotación ya no (DEC-195): se pide sitio para una entrada completa.
        a.setItem(prueba, 'x'.repeat(ESPACIO_DE_PRUEBA));
        a.removeItem(prueba);
        return true;
      } catch {
        return false;
      }
    },
    anotar(e, ahora = Date.now()) {
      const todas = leer(ahora);
      // Volver a anotar el mismo envío (misma clave) no reinicia su primer envío.
      const previa = todas.find(
        (x) => o.idDe(x) === o.idDe(e as unknown as E) && x.clave === e.clave,
      );
      // Con la sesión ya cerrada, volver a anotar el mismo envío conserva su dueño.
      const duenoId = previa?.duenoId ?? idDelServidor(e.usuarioId);
      // Una entrada nueva no lo lleva: su latido es su envío hasta la primera renovación, que lo fija.
      const entrada = {
        ...e,
        ...(duenoId ? { duenoId } : {}),
        ...(previa ? { enviadoEn: enviadoEnDe(previa) } : {}),
        dueno: duenoDeEstaPestana(),
        latido: ahora,
      } as unknown as Guardada<E>;
      const id = o.idDe(entrada);
      // Lo que esta pestaña vuelve a anotar sobre un envío ajeno vivo no se pisa.
      if (todas.some((x) => o.idDe(x) === id && deOtraViva(x, ahora))) return false;
      return escribir([...todas.filter((x) => o.idDe(x) !== id), entrada]);
    },
    renovarLatido(id, ahora = Date.now()) {
      const todas = leer(ahora);
      if (!todas.some((e) => o.idDe(e) === id && e.dueno === duenoDeEstaPestana())) return;
      escribir(
        todas.map((e) =>
          o.idDe(e) === id ? { ...e, enviadoEn: enviadoEnDe(e), latido: ahora } : e,
        ),
      );
    },
    sinResolver(usuarioId, ahora = Date.now(), donde = () => true) {
      return delDueno(usuarioId, ahora, donde).filter((e) => !deOtraViva(e, ahora));
    },
    deOtraPestana(usuarioId, ahora = Date.now(), donde = () => true) {
      return delDueno(usuarioId, ahora, donde).filter((e) => deOtraViva(e, ahora));
    },
    pendientesDe(usuarioId, ahora = Date.now(), donde = () => true) {
      return delDueno(usuarioId, ahora, donde);
    },
    tomar(id, ahora = Date.now(), abandonada = false) {
      const todas = leer(ahora);
      const e = todas.find((x) => o.idDe(x) === id);
      if (!e || (!abandonada && deOtraViva(e, ahora))) return false;
      return escribir(
        todas.map((x) =>
          x === e
            ? { ...x, enviadoEn: enviadoEnDe(x), dueno: duenoDeEstaPestana(), latido: ahora }
            : x,
        ),
      );
    },
    resolver(id, ahora = Date.now()) {
      const todas = leer(ahora);
      escribir(todas.filter((e) => o.idDe(e) !== id || e.dueno !== duenoDeEstaPestana()));
    },
  };
}
