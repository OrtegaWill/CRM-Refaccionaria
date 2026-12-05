import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CARGA, FIN } from './datos-de-prueba';
import { SaldosIniciales } from './saldos-iniciales';

const SI = `${FIN}/saldos-iniciales`;
const LISTA = `${SI}?pagina=1&tamano=50`;
const DETALLE = `${SI}/ca-1?pagina=1&tamano=50`;

async function montar(p = ['fin.saldo_inicial.cargar'], lista: object[] = []) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(SaldosIniciales);
  f.detectChanges();
  await asentar(f);
  if (p.includes('fin.saldo_inicial.cargar')) ctl.expectOne(LISTA).flush(pagina(lista));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

const el = <T extends Element = HTMLButtonElement>(m: Montaje, s: string) =>
  m.el.querySelector(s) as unknown as T;
const campo = (m: Montaje, etiqueta: string) => campoPorEtiqueta(m.el, etiqueta);

async function poner(m: Montaje, etiqueta: string, texto: string) {
  escribir(campo(m, etiqueta), texto);
  await asentar(m.f);
}

async function elegirArchivo(m: Montaje, nombre = 'saldos.csv') {
  const entrada = el<HTMLInputElement>(m, '[data-archivo]');
  const archivo = new File(['cliente,tipo,referencia\nEXT-1,cargo,ANT-0001'], nombre, {
    type: 'text/csv',
  });
  Object.defineProperty(entrada, 'files', { value: [archivo], configurable: true });
  entrada.dispatchEvent(new Event('change'));
  await asentar(m.f);
}

async function pedirSimulacion(m: Montaje) {
  el(m, '[data-simular]').click();
  await asentar(m.f);
  return m.ctl.expectOne((r) => r.method === 'POST' && r.url === SI);
}

/** Responde lo que sigue a una carga nueva: la relectura de la lista y su detalle. */
async function responderCarga(m: Montaje, detalle: object = CARGA) {
  await asentar(m.f);
  m.ctl.match(LISTA).forEach((r) => r.flush(pagina([])));
  m.ctl.match(DETALLE).forEach((r) => r.flush(detalle));
  await asentar(m.f);
}

async function simulado(m: Montaje, respuesta: object = CARGA) {
  await poner(m, 'Fecha de corte', '2026-11-30');
  await elegirArchivo(m);
  (await pedirSimulacion(m)).flush(respuesta);
  await responderCarga(m, respuesta);
}

async function totales(m: Montaje, porCobrar = '800.3', aFavor = '50.2') {
  await poner(m, 'Total por cobrar', porCobrar);
  await poner(m, 'Total a favor', aFavor);
}

async function aplicar(m: Montaje) {
  el(m, '[data-aplicar]').click();
  await asentar(m.f);
}
const envioDeAplicar = (m: Montaje) => m.ctl.expectOne((r) => r.method === 'POST' && r.url === SI);

const claves = (f: FormData) => {
  const k: string[] = [];
  f.forEach((_, n) => k.push(n));
  return k.sort();
};

/** Llama al envío aunque el botón esté apagado o no exista: la guarda no puede depender solo del botón. */
const forzarAplicar = (m: Montaje) =>
  (componenteDe(m.el) as unknown as { aplicar(e: Event): Promise<void> }).aplicar(
    new Event('submit'),
  );

describe('Saldos iniciales de cartera (IT-225; SPEC-FIN-001 §14)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin fin.saldo_inicial.cargar no ofrece nada ni pide nada, aunque tenga los demás permisos de FIN (§14.5)', async () => {
    const m = await montar([
      'fin.credito.administrar',
      'fin.abono.registrar',
      'fin.saldo_inicial.autorizar_reversa',
    ]);
    expect(m.el.textContent).toContain('No tienes permiso para cargar saldos iniciales');
    expect(el(m, '[data-archivo]')).toBeNull();
    expect(el(m, '[data-plantilla]')).toBeNull();
    m.ctl.expectNone((r) => r.url.startsWith(SI));
  });

  it('explica las columnas y pide la plantilla al servidor', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    for (const c of ['cliente', 'tipo', 'referencia', 'fecha_documento', 'vence', 'saldo'])
      expect(t).toContain(c);
    el(m, '[data-plantilla]').click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${SI}/plantilla`);
    expect(r.request.method).toBe('GET');
    r.flush(new Blob(['cliente']));
    await asentar(m.f);
  });

  it('simular manda exactamente archivo, simular=true y fechaCorte, con clave; una fecha mala o un .xlsx no salen', async () => {
    const m = await montar();
    await elegirArchivo(m, 'saldos.xlsx');
    expect(el(m, '[data-rechazo]').textContent).toContain('.csv');
    expect(el(m, '[data-simular]').disabled).toBe(true);
    await elegirArchivo(m);
    await poner(m, 'Fecha de corte', '30/11/2026');
    el(m, '[data-simular]').click();
    await asentar(m.f);
    m.ctl.expectNone(SI);
    await poner(m, 'Fecha de corte', '2026-11-30');
    const s = await pedirSimulacion(m);
    const f = s.request.body as FormData;
    expect(claves(f)).toEqual(['archivo', 'fechaCorte', 'simular']);
    expect(f.get('simular')).toBe('true');
    expect(f.get('fechaCorte')).toBe('2026-11-30');
    expect((f.get('archivo') as File).name).toBe('saldos.csv');
    expect(s.request.headers.get('Idempotency-Key')).toBeTruthy();
    s.flush(CARGA);
    await responderCarga(m);
    expect(el(m, '[data-resumen]').textContent).toContain('$800.30');
    expect(el(m, '[data-resumen-clientes]').textContent).toContain('Excede su límite');
    expect(el(m, '[data-advertencias]').textContent).toContain('El documento ya venció.');
  });

  it('CA-SI-1/R10: sin simulación sin errores no se puede aplicar, ni forzando el envío', async () => {
    const m = await montar();
    await poner(m, 'Fecha de corte', '2026-11-30');
    await elegirArchivo(m);
    expect(el(m, '[data-aplicar]')).toBeNull();
    await forzarAplicar(m);
    m.ctl.expectNone(SI);
    const conError = {
      ...CARGA,
      filasConError: 1,
      filasCorrectas: 2,
      errores: [{ fila: 3, columna: 'vence', codigo: 'x', mensaje: 'Vence antes de la fecha.' }],
    };
    (await pedirSimulacion(m)).flush(conError);
    await responderCarga(m, conError);
    expect(el(m, '[data-errores]').textContent).toContain('Vence antes de la fecha.');
    expect(el(m, '[data-aplicar]')).toBeNull();
    await forzarAplicar(m);
    m.ctl.expectNone(SI);
  });

  it('CA-SI-2/R11: no se aplica sin los totales de control; una coma no se acepta', async () => {
    const m = await montar();
    await simulado(m);
    // Nunca se rellenan con la suma del archivo: conciliar es contra el sistema anterior.
    expect(campo(m, 'Total por cobrar')?.value).toBe('');
    expect(campo(m, 'Total a favor')?.value).toBe('');
    const apagado = async () => {
      expect(el(m, '[data-aplicar]').disabled).toBe(true);
      await forzarAplicar(m);
      m.ctl.expectNone(SI);
    };
    await apagado();
    await poner(m, 'Total por cobrar', '800.30');
    await apagado();
    await poner(m, 'Total por cobrar', '');
    await poner(m, 'Total a favor', '50.20');
    await apagado();
    await poner(m, 'Total por cobrar', '800,30');
    expect(m.el.textContent).toContain('punto decimal');
    await apagado();
    await poner(m, 'Total por cobrar', '800.30');
    await poner(m, 'Número de cargos', '2.5');
    await apagado();
    await poner(m, 'Número de cargos', '');
    expect(el(m, '[data-aplicar]').disabled).toBe(false);
  });

  it('aplicar manda la huella y los totales escritos, exactos; las cuentas solo si se escriben', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m);
    await aplicar(m);
    const a = envioDeAplicar(m);
    const f = a.request.body as FormData;
    expect(claves(f)).toEqual([
      'archivo',
      'fechaCorte',
      'huella',
      'simular',
      'totalAFavorEsperado',
      'totalPorCobrarEsperado',
    ]);
    expect(f.get('simular')).toBe('false');
    expect(f.get('huella')).toBe('h-sim-1');
    expect(f.get('totalPorCobrarEsperado')).toBe('800.30');
    expect(f.get('totalAFavorEsperado')).toBe('50.20');
    expect(a.request.headers.get('Idempotency-Key')).toBeTruthy();
    const aplicada = { ...CARGA, estado: 'aplicada' };
    a.flush(aplicada, { status: 201, statusText: 'Created' });
    await responderCarga(m, aplicada);
    expect(m.el.textContent).toContain('Saldos aplicados');
    expect(el(m, '[data-aplicar]')).toBeNull();
    expect(el<HTMLInputElement>(m, '[data-archivo]').value).toBe('');
  });

  it('con las cuentas escritas viajan partidasCargoEsperadas y partidasFavorEsperadas (P-SI-3)', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m, '800.30', '0');
    await poner(m, 'Número de cargos', '2');
    await poner(m, 'Número de saldos a favor', '0');
    await aplicar(m);
    const f = envioDeAplicar(m).request.body as FormData;
    expect(f.get('totalAFavorEsperado')).toBe('0.00');
    expect(f.get('partidasCargoEsperadas')).toBe('2');
    expect(f.get('partidasFavorEsperadas')).toBe('0');
  });

  it('cambiar el archivo o la fecha de corte descarta la simulación y los totales (R10)', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m);
    await poner(m, 'Fecha de corte', '2026-11-29');
    expect(el(m, '[data-aplicar]')).toBeNull();
    await forzarAplicar(m);
    m.ctl.expectNone(SI);
    (await pedirSimulacion(m)).flush(CARGA);
    await responderCarga(m);
    expect(campo(m, 'Total por cobrar')?.value).toBe('');
    await elegirArchivo(m, 'otro.csv');
    expect(el(m, '[data-aplicar]')).toBeNull();
  });

  it('la respuesta de simular que llega tarde, con otro archivo elegido, no habilita nada (L29)', async () => {
    const m = await montar();
    await poner(m, 'Fecha de corte', '2026-11-30');
    await elegirArchivo(m);
    const s = await pedirSimulacion(m);
    const c = componenteDe(m.el) as unknown as { elegir(f: unknown): void };
    c.elegir([new File(['x'], 'otro.csv')]);
    await asentar(m.f);
    s.flush(CARGA);
    await asentar(m.f);
    expect(el(m, '[data-resultado]')).toBeNull();
    expect(el(m, '[data-aplicar]')).toBeNull();
  });

  it('totales que no cuadran: lo dice con lo calculado y lo capturado, y se puede corregir sin simular otra vez', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m, '800.31');
    await aplicar(m);
    envioDeAplicar(m).flush(
      {
        codigo: 'fin.saldo_inicial.totales_no_cuadran',
        calculado: { porCobrar: 800.3, aFavor: 50.2 },
        esperado: { porCobrar: 800.31, aFavor: 50.2 },
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(el(m, '[data-error]').textContent).toContain('no coinciden');
    const d = [...m.el.querySelectorAll('[data-diferencia]')].map((x) => x.textContent ?? '');
    expect(d[0]).toContain('$800.30');
    expect(d[1]).toContain('$800.31');
    expect(el(m, '[data-aplicar]').disabled).toBe(false);
  });

  it('con_errores muestra la carga fallida y obliga a simular otra vez; simulacion_obsoleta también', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m);
    await aplicar(m);
    envioDeAplicar(m).flush(
      { codigo: 'fin.saldo_inicial.con_errores', cargaId: 'ca-2' },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    m.ctl.match(LISTA).forEach((r) => r.flush(pagina([])));
    m.ctl.expectOne(`${SI}/ca-2?pagina=1&tamano=50`).flush({
      ...CARGA,
      id: 'ca-2',
      estado: 'fallida',
      errores: [{ fila: 2, columna: 'cliente', codigo: 'x', mensaje: 'No se encontró.' }],
    });
    await asentar(m.f);
    expect(el(m, '[data-errores]').textContent).toContain('No se encontró.');
    expect(el(m, '[data-aplicar]')).toBeNull();
    (await pedirSimulacion(m)).flush(CARGA);
    await responderCarga(m);
    await totales(m);
    await aplicar(m);
    envioDeAplicar(m).flush(
      { codigo: 'fin.saldo_inicial.simulacion_obsoleta' },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(el(m, '[data-error]').textContent).toContain('Simula otra vez');
    expect(el(m, '[data-aplicar]')).toBeNull();
  });

  it('respuesta perdida al aplicar: queda congelado y se repite igual, con la misma clave (L27)', async () => {
    const m = await montar();
    await simulado(m);
    await totales(m);
    await aplicar(m);
    const primero = envioDeAplicar(m);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(el(m, '[data-por-confirmar]')).not.toBeNull();
    expect(el(m, '[data-aplicar]').disabled).toBe(true);
    expect(el<HTMLInputElement>(m, '[data-archivo]').disabled).toBe(true);
    await forzarAplicar(m);
    m.ctl.expectNone(SI);
    el(m, '[data-reintentar]').click();
    await asentar(m.f);
    const segundo = envioDeAplicar(m);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(primero.request.body);
    segundo.flush({ ...CARGA, estado: 'aplicada' });
    await responderCarga(m, { ...CARGA, estado: 'aplicada' });
    expect(el(m, '[data-por-confirmar]')).toBeNull();
    expect(m.el.textContent).toContain('Saldos aplicados');
  });

  it('lista las cargas con su estado y abre el detalle', async () => {
    const m = await montar(undefined, [{ ...CARGA, estado: 'aplicada' }]);
    expect(m.el.textContent).toContain('saldos.csv');
    expect(m.el.textContent).toContain('Aplicada');
    const c = componenteDe(m.el) as unknown as { abrir(c: object): Promise<void> };
    void c.abrir(CARGA);
    await asentar(m.f);
    m.ctl.expectOne(DETALLE).flush({ ...CARGA, estado: 'aplicada' });
    await asentar(m.f);
    expect(capa().textContent).toContain('ANT-0001');
  });

  it('un error al listar se dice como error', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fin.saldo_inicial.cargar'));
    const f = TestBed.createComponent(SaldosIniciales);
    await asentar(f);
    ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')).not.toBeNull();
    ctl.expectNone(`${API}/core/catalogos/motivos`);
  });

  it('axe, con la simulación y los totales a la vista', async () => {
    const m = await montar(undefined, [CARGA]);
    await simulado(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
