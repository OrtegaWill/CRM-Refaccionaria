import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';
import { INTERVALO_AVANCE_TER_MS, ImportacionDeTercerosPantalla } from './importacion-terceros';
import { Terceros } from './terceros';

// Literales propios del contrato de SPEC-TER-001 §14.2 (L4). Datos inventados.
const I = `${API}/ter/importaciones`;
const LISTA = `${I}?pagina=1&tamano=20`;
const TODOS = [
  'ter.tercero.consultar',
  'ter.tercero.crear',
  'ter.tercero.editar',
  'ter.tercero.condiciones',
  'ter.tercero.importar',
];
const SIMULADA = {
  id: 'i-1',
  estado: 'simulada',
  nombreArchivo: 'terceros.csv',
  simular: true,
  huella: 'sha-9',
  totalFilas: 3,
  filasCorrectas: 3,
  filasConError: 0,
  filasConAdvertencia: 1,
  tercerosCreados: 2,
  tercerosActualizados: 1,
  filasSinCambio: 0,
  errores: [],
  advertencias: [
    {
      fila: 4,
      columna: 'nombre',
      codigo: 'ter.importacion.posible_duplicado',
      mensaje: 'Nombre parecido a otra ficha',
    },
  ],
  totalErrores: 0,
  avance: 100,
  creadoPor: { id: 'u', nombre: 'Persona de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  aplicadaEn: null,
};
const APLICADA = { ...SIMULADA, id: 'i-2', estado: 'aplicada', simular: false };
const CREADA = { status: 201, statusText: 'Created' };

async function montar(concedidos = TODOS, intervalo = 600_000) {
  const ctl = configurar([], {}, [{ provide: INTERVALO_AVANCE_TER_MS, useValue: intervalo }]);
  await conSesion(ctl, permisos(...concedidos));
  const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
  f.detectChanges();
  if (concedidos.includes('ter.tercero.importar')) ctl.expectOne(LISTA).flush(pagina([], 20));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montaje = Omit<Awaited<ReturnType<typeof montar>>, 'f'> & { f: ComponentFixture<unknown> };

const q = (m: Montaje, s: string) => m.el.querySelector(s) as HTMLElement | null;
const deshabilitado = (m: Montaje, s: string) => (q(m, s) as HTMLButtonElement).disabled;

async function elegir(m: Montaje, nombre = 'terceros.csv') {
  const input = q(m, '[data-archivo]') as HTMLInputElement;
  const archivo = new File(['clave_externa,nombre,roles'], nombre, { type: 'text/csv' });
  Object.defineProperty(input, 'files', { value: [archivo], configurable: true });
  input.dispatchEvent(new Event('change'));
  await asentar(m.f);
}

async function pulsar(m: Montaje, selector: string) {
  q(m, selector)!.click();
  await asentar(m.f);
}

async function simular(m: Montaje, respuesta: object = SIMULADA) {
  await elegir(m);
  await pulsar(m, '[data-simular]');
  const envio = m.ctl.expectOne(I);
  envio.flush(respuesta, CREADA);
  await asentar(m.f);
  m.ctl.expectOne(LISTA).flush(pagina([], 20));
  await asentar(m.f);
  return envio;
}

const campos = (cuerpo: unknown) => {
  const d = cuerpo as FormData;
  const claves: string[] = [];
  d.forEach((_, k) => claves.push(k));
  return claves;
};
const pausa = () => new Promise((r) => setTimeout(r, 30));

describe('Importación de clientes y proveedores (IT-203; SPEC-TER-001 §14)', () => {
  afterEach(limpiar);

  it('IMP-5: sin ter.tercero.importar no se pide la lista ni se puede enviar', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.tercero.crear', 'ter.tercero.editar']);
    await elegir(m);
    expect(deshabilitado(m, '[data-simular]')).toBe(true);
    m.ctl.expectNone(LISTA);
  });

  it('IMP-5: sin crear o editar lo dice y no deja simular; sin condiciones, lo avisa', async () => {
    const sin = await montar(['ter.tercero.importar', 'ter.tercero.crear']);
    await elegir(sin);
    expect(q(sin, '[data-sin-permisos]')).not.toBeNull();
    expect(deshabilitado(sin, '[data-simular]')).toBe(true);
    TestBed.resetTestingModule();
    const m = await montar(['ter.tercero.importar', 'ter.tercero.crear', 'ter.tercero.editar']);
    await elegir(m);
    expect(q(m, '[data-sin-condiciones]')).not.toBeNull();
    expect(deshabilitado(m, '[data-simular]')).toBe(false);
  });

  it('caso 1: baja la plantilla de GET /ter/importaciones/plantilla', async () => {
    const m = await montar();
    vi.stubGlobal(
      'URL',
      Object.assign(URL, { createObjectURL: () => 'blob:prueba', revokeObjectURL: vi.fn() }),
    );
    const bajados: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      bajados.push(this.download);
    });
    await pulsar(m, '[data-plantilla]');
    const r = m.ctl.expectOne(`${I}/plantilla`);
    expect(r.request.method).toBe('GET');
    expect(r.request.responseType).toBe('blob');
    r.flush(new Blob(['clave_externa']));
    await asentar(m.f);
    expect(bajados).toEqual(['plantilla-terceros.csv']);
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('las columnas explicadas son las de §14.4, en su orden', async () => {
    const m = await montar();
    const nombres = Array.from(m.el.querySelectorAll('[data-columnas] tbody th')).map((t) =>
      (t.textContent ?? '').trim(),
    );
    expect(nombres.join(',')).toBe(
      'clave_externa,nombre,tipo_persona,nombre_comercial,identificador_fiscal,roles,clasificacion,' +
        'contacto_nombre,contacto_puesto,telefono,telefono_alterno,correo,direccion_tipo,calle,' +
        'numero_exterior,numero_interior,colonia,municipio,estado,codigo_postal,pais,referencias,' +
        'lista_precio,descuento_porcentaje,descuento_tope,descuento_desde,descuento_hasta,' +
        'condiciones_pago,plazo_entrega_dias,moneda',
    );
  });

  it('un .xlsx se rechaza indicando guardarlo como CSV', async () => {
    const m = await montar();
    await elegir(m, 'terceros.xlsx');
    expect(q(m, '[data-rechazo]')?.textContent).toContain('CSV');
    expect(deshabilitado(m, '[data-simular]')).toBe(true);
  });

  it('IMP-4: sin simular no se aplica; simular manda solo archivo y simular=true, con clave', async () => {
    const m = await montar();
    await elegir(m);
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
    await pulsar(m, '[data-aplicar]');
    m.ctl.expectNone(I);
    const envio = await simular(m);
    expect(envio.request.method).toBe('POST');
    expect(campos(envio.request.body)).toEqual(['archivo', 'simular']);
    expect((envio.request.body as FormData).get('simular')).toBe('true');
    expect(envio.request.headers.get('Idempotency-Key')).toBeTruthy();
    const resumen = q(m, '[data-resumen]')!.textContent!.replace(/\s+/g, ' ');
    expect(resumen).toContain('3 filas, 3 correctas, 0 con error, 1 con advertencia');
    expect(resumen).toContain('Terceros creados: 2, actualizados: 1; filas sin cambio: 0');
    expect(q(m, '[data-lista="advertencias"]')?.textContent).toContain('Nombre parecido');
    expect(deshabilitado(m, '[data-aplicar]')).toBe(false);
  });

  it('IMP-2 e IMP-4: aplicar manda simular=false, la huella del servidor, un id y otra clave', async () => {
    const m = await montar();
    const sim = await simular(m);
    await pulsar(m, '[data-aplicar]');
    expect(q(m, '[data-aplicando]')?.textContent).toContain('3 filas');
    const real = m.ctl.expectOne(I);
    const d = real.request.body as FormData;
    expect(campos(d)).toEqual(['archivo', 'simular', 'huella', 'id']);
    expect(d.get('simular')).toBe('false');
    expect(d.get('huella')).toBe('sha-9');
    expect(d.get('id')).toMatch(/^[0-9a-f-]{36}$/);
    expect(real.request.headers.get('Idempotency-Key')).not.toBe(
      sim.request.headers.get('Idempotency-Key'),
    );
    real.flush(APLICADA, CREADA);
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await asentar(m.f);
    expect(q(m, '[data-resultado]')?.textContent).toContain('Importación aplicada');
    expect(q(m, '[data-aplicando]')).toBeNull();
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
  });

  it('IMP-1: una simulación con errores muestra fila, columna y mensaje y no deja aplicar', async () => {
    const m = await montar();
    await simular(m, {
      ...SIMULADA,
      filasCorrectas: 2,
      filasConError: 1,
      totalErrores: 1,
      errores: [
        {
          fila: 3,
          columna: 'roles',
          codigo: 'ter.tercero.rol_no_valido',
          mensaje: 'Rol no admitido',
        },
      ],
    });
    const celdas = Array.from(m.el.querySelectorAll('[data-lista="errores"] tbody td')).map((c) =>
      c.textContent!.trim(),
    );
    expect(celdas).toEqual(['3', 'roles', 'Rol no admitido']);
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
    expect(q(m, '[data-observaciones-siguiente]')).toBeNull();
  });

  it('pagina errores y advertencias con GET /{id}?pagina&tamano=100', async () => {
    const m = await montar();
    const fila = (n: number) => ({
      fila: n,
      columna: null,
      codigo: 'core.datos_invalidos',
      mensaje: `Error de la fila ${n}`,
    });
    const cien = Array.from({ length: 100 }, (_, i) => fila(i + 2));
    await simular(m, { ...SIMULADA, filasConError: 101, totalErrores: 101, errores: cien });
    await pulsar(m, '[data-observaciones-siguiente]');
    m.ctl
      .expectOne(`${I}/i-1?pagina=2&tamano=100`)
      .flush({ ...SIMULADA, filasConError: 101, totalErrores: 101, errores: [fila(102)] });
    await asentar(m.f);
    expect(q(m, '[data-pagina-observaciones]')?.textContent).toContain('2');
    expect(q(m, '[data-lista="errores"]')?.textContent).toContain('Error de la fila 102');
    expect(deshabilitado(m, '[data-observaciones-siguiente]')).toBe(true);
    expect(deshabilitado(m, '[data-observaciones-anterior]')).toBe(false);
  });

  it('IMP-1: con_errores al aplicar no aplica nada, lee la carga fallida y exige simular otra vez', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    m.ctl.expectOne(I).flush(
      {
        codigo: 'ter.importacion.con_errores',
        importacionId: 'i-7',
        detalle: [{ campo: 'fila 2', mensaje: 'Identificador de otra ficha' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    m.ctl.expectOne(`${I}/i-7?pagina=1&tamano=100`).flush({
      ...APLICADA,
      id: 'i-7',
      estado: 'fallida',
      filasConError: 1,
      errores: [{ fila: 2, columna: null, codigo: 'x', mensaje: 'Identificador de otra ficha' }],
    });
    await asentar(m.f);
    expect(q(m, '[data-error]')?.textContent).toContain('no se aplicó nada');
    expect(q(m, '[data-detalle]')?.textContent).toContain('fila 2');
    expect(q(m, '[data-resultado]')?.textContent).toContain('La carga falló');
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
  });

  it('IMP-4: simulacion_obsoleta pide simular de nuevo', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    m.ctl
      .expectOne(I)
      .flush({ codigo: 'ter.importacion.simulacion_obsoleta' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(q(m, '[data-error]')?.textContent).toContain('Simula de nuevo');
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
  });

  it('cambiar de archivo después de simular exige simular de nuevo', async () => {
    const m = await montar();
    await simular(m);
    await elegir(m, 'otro.csv');
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
  });

  it('L27: respuesta perdida de algo que sí se aplicó: se congela y se repite igual, con la misma clave', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const primero = m.ctl.expectOne(I);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(q(m, '[data-por-confirmar]')).not.toBeNull();
    for (const s of ['[data-archivo]', '[data-simular]', '[data-aplicar]'])
      expect(deshabilitado(m, s)).toBe(true);
    await pulsar(m, '[data-reintentar]');
    const segundo = m.ctl.expectOne(I);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    for (const campo of ['archivo', 'simular', 'huella', 'id'])
      expect((segundo.request.body as FormData).get(campo)).toEqual(
        (primero.request.body as FormData).get(campo),
      );
    segundo.flush(APLICADA, CREADA);
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await asentar(m.f);
    expect(q(m, '[data-por-confirmar]')).toBeNull();
    expect(q(m, '[data-resultado]')?.textContent).toContain('Importación aplicada');
  });

  it('IMP-6: mientras la petición sigue abierta consulta el avance con su id; un 404 no estorba', async () => {
    const m = await montar(TODOS, 5);
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const real = m.ctl.expectOne(I);
    const id = (real.request.body as FormData).get('id') as string;
    await pausa();
    m.ctl
      .expectOne(`${I}/${id}?pagina=1&tamano=1`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(q(m, '[data-error]')).toBeNull();
    await pausa();
    m.ctl
      .expectOne(`${I}/${id}?pagina=1&tamano=1`)
      .flush({ ...APLICADA, id, estado: 'procesando', avance: 40 });
    await asentar(m.f);
    expect(q(m, '[data-avance]')?.textContent).toContain('40 %');
    real.flush(APLICADA, CREADA);
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    // Una consulta que ya iba en camino puede quedar; contestada, no vuelve a preguntar ni cambia nada.
    m.ctl.match((r) => r.url.startsWith(`${I}/`)).forEach((r) => r.flush(APLICADA));
    await pausa();
    m.ctl.expectNone((r) => r.url.startsWith(`${I}/`));
  });

  it('IMP-6: con 202 en cola consulta hasta terminar y muestra el resultado', async () => {
    const m = await montar(TODOS, 5);
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const real = m.ctl.expectOne(I);
    const cola = { ...APLICADA, estado: 'procesando', avance: 0, totalFilas: 6000 };
    real.flush(cola, { status: 202, statusText: 'Accepted' });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    expect(q(m, '[data-procesando]')?.textContent).toContain('0 %');
    await pausa();
    m.ctl.expectOne(`${I}/i-2?pagina=1&tamano=100`).flush({ ...cola, avance: 60 });
    await asentar(m.f);
    expect(q(m, '[data-procesando]')?.textContent).toContain('60 %');
    await pausa();
    m.ctl.expectOne(`${I}/i-2?pagina=1&tamano=100`).flush({ ...APLICADA, totalFilas: 6000 });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await asentar(m.f);
    expect(q(m, '[data-procesando]')).toBeNull();
    expect(q(m, '[data-resultado]')?.textContent).toContain('Importación aplicada');
  });

  it('sin cargas lo dice', async () => {
    const m = await montar();
    expect(q(m, '[data-vacio]')).not.toBeNull();
  });

  it('la lista de cargas (sin listas por fila) permite ver el detalle de una', async () => {
    const otra = await montarConCargas();
    await pulsar(otra, '[aria-label="Ver la carga de terceros.csv"]');
    otra.ctl.expectOne(`${I}/i-2?pagina=1&tamano=100`).flush(APLICADA);
    await asentar(otra.f);
    expect(q(otra, '[data-resultado]')?.textContent).toContain('Importación aplicada');
  });

  it('un error al listar las cargas se dice y se puede reintentar', async () => {
    const ctl = configurar([]);
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('[data-error-cargas] button')!.click();
    ctl.expectOne(LISTA).flush(pagina([], 20));
  });

  it('axe: vacía y con resultado', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await simular(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

async function montarConCargas(): Promise<Montaje> {
  const ctl = configurar([]);
  await conSesion(ctl, permisos(...TODOS));
  const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
  f.detectChanges();
  const carga = { ...APLICADA, errores: undefined, advertencias: undefined };
  ctl.expectOne(LISTA).flush(pagina([carga], 20));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Entrada a la importación desde Terceros (IT-203; SPEC-TER-001 §14.10)', () => {
  afterEach(limpiar);

  async function lista(concedidos: string[]) {
    const ctl = configurar([]);
    await conSesion(ctl, permisos(...concedidos));
    const f = TestBed.createComponent(Terceros);
    f.detectChanges();
    await asentar(f);
    ctl.match(() => true).forEach((r) => r.flush(pagina([])));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('IMP-5: sin ter.tercero.importar la entrada no aparece', async () => {
    const m = await lista(['ter.tercero.consultar', 'ter.tercero.crear', 'ter.tercero.editar']);
    expect(q(m, '[data-importar]')).toBeNull();
  });

  it('con el permiso la entrada lleva a /clientes/importacion', async () => {
    const m = await lista(TODOS);
    const navegar = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await pulsar(m, '[data-importar]');
    expect(navegar).toHaveBeenCalledWith(['/clientes/importacion']);
  });
});

/** La vista se destruye al cambiar de subsección y se crea otra al volver. */
async function volverAEntrar(m: Montaje): Promise<Montaje> {
  m.f.destroy();
  const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
  f.detectChanges();
  m.ctl.expectOne(LISTA).flush(pagina([], 20));
  await asentar(f);
  return { f, ctl: m.ctl, el: f.nativeElement as HTMLElement };
}

describe('El estado sobrevive al cambiar de subsección (IT-228; SPEC-TER-001 §14.10)', () => {
  afterEach(limpiar);

  it('la simulación sigue vigente al volver: se aplica con la misma huella y el mismo archivo', async () => {
    const m = await montar();
    const primero = await simular(m);
    const otra = await volverAEntrar(m);
    expect(q(otra, '[data-elegido]')?.textContent).toContain('terceros.csv');
    expect(q(otra, '[data-resultado]')).not.toBeNull();
    await pulsar(otra, '[data-aplicar]');
    const aplicar = otra.ctl.expectOne(I);
    const cuerpo = aplicar.request.body as FormData;
    expect(cuerpo.get('huella')).toBe('sha-9');
    expect(cuerpo.get('archivo')).toEqual((primero.request.body as FormData).get('archivo'));
  });

  it('L27: el envío sin respuesta se conserva con su clave y su id al volver', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const primero = m.ctl.expectOne(I);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    const otra = await volverAEntrar(m);
    expect(q(otra, '[data-por-confirmar]')).not.toBeNull();
    expect(deshabilitado(otra, '[data-aplicar]')).toBe(true);
    await pulsar(otra, '[data-reintentar]');
    const segundo = otra.ctl.expectOne(I);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    const id = (primero.request.body as FormData).get('id');
    expect(id).toBeTruthy();
    expect((segundo.request.body as FormData).get('id')).toBe(id);
  });

  it('la respuesta que llega con la vista cerrada se muestra al volver', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const real = m.ctl.expectOne(I);
    m.f.destroy();
    real.flush(APLICADA, CREADA);
    await pausa();
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
    f.detectChanges();
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-resultado]')?.textContent).toContain('Importación aplicada');
  });

  it('IMP-6: fuera de la vista no se consulta el avance; al volver se reanuda con el mismo id', async () => {
    const m = await montar(TODOS, 5);
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const real = m.ctl.expectOne(I);
    const id = (real.request.body as FormData).get('id') as string;
    m.f.destroy();
    m.ctl.match((r) => r.url.startsWith(`${I}/`));
    await pausa();
    m.ctl.expectNone((r) => r.url.startsWith(`${I}/`));
    const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
    f.detectChanges();
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await pausa();
    m.ctl.expectOne(`${I}/${id}?pagina=1&tamano=1`);
    f.destroy();
  });

  it('IMP-6: una carga en cola deja de consultarse al salir y se reanuda al volver', async () => {
    const m = await montar(TODOS, 5);
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    m.ctl
      .expectOne(I)
      .flush({ ...APLICADA, estado: 'procesando', avance: 0 }, { status: 202, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    m.f.destroy();
    m.ctl.match((r) => r.url.startsWith(`${I}/`));
    await pausa();
    m.ctl.expectNone((r) => r.url.startsWith(`${I}/`));
    const f = TestBed.createComponent(ImportacionDeTercerosPantalla);
    f.detectChanges();
    m.ctl.expectOne(LISTA).flush(pagina([], 20));
    await pausa();
    m.ctl.expectOne(`${I}/i-2?pagina=1&tamano=100`);
    f.destroy();
  });

  it('un envío sin confirmar cuenta como captura al cerrar sesión y al recargar', async () => {
    const m = await montar();
    const captura = TestBed.inject(CapturaServicio);
    await simular(m);
    expect(captura.hay()).toBe(false);
    await pulsar(m, '[data-aplicar]');
    expect(captura.hay()).toBe(true);
    m.ctl.expectOne(I).error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    m.f.destroy();
    expect(captura.hay()).toBe(true);
    const evento = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(evento);
    expect(evento.defaultPrevented).toBe(true);
  });

  it('al terminar la sesión se borran archivo, simulación y envío, y una respuesta tardía no vuelve', async () => {
    const m = await montar();
    await simular(m);
    await pulsar(m, '[data-aplicar]');
    const real = m.ctl.expectOne(I);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    real.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    await conSesion(m.ctl, permisos(...TODOS));
    m.ctl.match(() => true);
    await asentar(m.f);
    expect(q(m, '[data-por-confirmar]')).toBeNull();
    expect(q(m, '[data-elegido]')).toBeNull();
    expect(q(m, '[data-resultado]')).toBeNull();
    expect(deshabilitado(m, '[data-aplicar]')).toBe(true);
  });
});

describe('Ida y vuelta por las rutas (IT-228)', () => {
  afterEach(limpiar);

  async function abrir(concedidos: string[]) {
    const ctl = configurar(routes, { banderas: { terCat: true } });
    await conSesion(ctl, permisos(...concedidos));
    const h = await RouterTestingHarness.create();
    const el = h.fixture.nativeElement as HTMLElement;
    document.body.appendChild(el);
    const m: Montaje = { f: h.fixture, ctl, el };
    const ir = async (url: string) => {
      await h.navigateByUrl(url);
      await estabilizar(m);
    };
    return { m, ir };
  }
  async function estabilizar(m: Montaje) {
    for (let i = 0; i < 4; i++) {
      await asentar(m.f);
      await pausa();
    }
    m.ctl.match((r) => r.method === 'GET').forEach((r) => r.flush(pagina([])));
    await asentar(m.f);
  }

  it('simular, ir a Terceros y volver conserva la simulación; «Volver a la lista» devuelve el foco', async () => {
    const { m, ir } = await abrir(TODOS);
    await ir('/clientes/importacion');
    expect(document.activeElement?.id).toBe('titulo-importacion-ter');
    await elegir(m);
    await pulsar(m, '[data-simular]');
    m.ctl.expectOne(I).flush(SIMULADA, CREADA);
    await estabilizar(m);
    await pulsar(m, '[data-volver]');
    await estabilizar(m);
    expect(TestBed.inject(Router).url).toBe('/clientes/terceros');
    expect(document.activeElement?.hasAttribute('data-importar')).toBe(true);
    await pulsar(m, '[data-importar]');
    await estabilizar(m);
    expect(TestBed.inject(Router).url).toBe('/clientes/importacion');
    expect(deshabilitado(m, '[data-aplicar]')).toBe(false);
    m.el.remove();
  });

  it('sin ter.tercero.consultar no se ofrece «Volver a la lista»', async () => {
    const { m, ir } = await abrir(['ter.tercero.importar']);
    await ir('/clientes');
    expect(TestBed.inject(Router).url).toBe('/clientes/importacion');
    expect(q(m, '[data-volver]')).toBeNull();
    m.el.remove();
  });
});
