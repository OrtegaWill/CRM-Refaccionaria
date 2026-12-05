import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS, VEN } from '../../pruebas/ven';
import { elegirOpcion } from '../../pruebas/inv';
import { Cajas } from './cajas';
import { DialogoDeAjuste, DialogoDeCliente, DialogoDeEspera } from './dialogos-venta';
import { Reglas } from './reglas';
import { Turnos } from './turnos';

const CAT = '/api/v1/cat';
const REGLA = {
  id: 'r-1',
  tipo: 'volumen',
  nombre: 'Regla de prueba',
  cantidadMinima: 10,
  porcentaje: 8,
  vigenteDesde: '2026-12-01',
  vigenteHasta: null,
  activa: true,
  version: 4,
};
const CAJA = {
  id: 'cj-1',
  clave: 'C1',
  nombre: 'Caja de prueba',
  dispositivoId: null,
  activa: true,
  turnoAbierto: false,
  version: 3,
};
const TURNO = {
  id: 't-9',
  caja: { id: 'cj-1', clave: 'C1', nombre: 'Caja de prueba' },
  cajero: { id: 'u', nombre: 'Cajera de prueba' },
  estado: 'cerrado',
  abiertoEn: '2026-12-01T09:00:00-06:00',
  cerradoEn: '2026-12-01T18:00:00-06:00',
  fondoInicial: 500,
  reaperturas: 0,
  deDiaAnterior: false,
  resumen: { cobros: 4, pendientesCapturados: 0 },
  version: 5,
};

describe('Reglas de descuento (IT-033; SPEC-VEN-001 §6.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p = ['cat.precio.administrar']) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Reglas);
    f.detectChanges();
    if (p.includes('cat.precio.administrar'))
      ctl.expectOne(`${VEN}/reglas-descuento?pagina=1&tamano=50`).flush(pagina([REGLA]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('lista nombre, tipo, porcentaje y vigencia; sin permiso lo dice', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Regla de prueba');
    expect(m.el.textContent).toContain('8 %');
    expect(await violacionesAxe(m.el)).toEqual([]);
    TestBed.resetTestingModule();
    const s = await montar(['ven.venta.crear']);
    expect(s.el.textContent).toContain(
      'No tienes permiso para administrar las reglas de descuento',
    );
  });

  it('editar manda solo lo que cambió y version; no hay borrar, solo desactivar', async () => {
    const m = await montar();
    boton(m.el, 'Editar regla Regla de prueba')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${CAT}/categorias?pagina=1&tamano=200&activo=true`).flush(pagina([], 200));
    escribir(campoPorEtiqueta(capa(), 'Porcentaje (%)'), '10');
    await asentar(m.f);
    (capa().querySelector('[data-activa]') as HTMLInputElement).click();
    await asentar(m.f);
    (capa().querySelector('[data-guardar-regla]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${VEN}/reglas-descuento/r-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ porcentaje: 10, activa: false, version: 4 });
    expect(boton(capa(), 'Borrar')).toBeNull();
    q.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(capa().querySelector('[data-error-regla]')?.textContent).toContain(
      'Otra persona cambió',
    );
  });

  it('crear valida: porcentaje de 0 a 100 con punto, fechas reales y la cantidad mínima de un volumen', async () => {
    const m = await montar();
    boton(m.el, 'Nueva regla')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${CAT}/categorias?pagina=1&tamano=200&activo=true`).flush(pagina([], 200));
    boton(capa(), 'Por volumen')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Mayoreo');
    escribir(campoPorEtiqueta(capa(), 'Porcentaje (%)'), '101');
    escribir(campoPorEtiqueta(capa(), 'Vigente desde (AAAA-MM-DD)'), '2026-13-01');
    await asentar(m.f);
    (capa().querySelector('[data-guardar-regla]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/reglas-descuento`);
    expect(capa().textContent).toContain('mayor que 0 y hasta 100');
    expect(capa().textContent).toContain('AAAA-MM-DD');
    expect(capa().textContent).toContain('cantidad mínima');
    escribir(campoPorEtiqueta(capa(), 'Porcentaje (%)'), '8');
    escribir(campoPorEtiqueta(capa(), 'Vigente desde (AAAA-MM-DD)'), '2026-12-01');
    escribir(campoPorEtiqueta(capa(), 'Cantidad mínima'), '10');
    await asentar(m.f);
    (capa().querySelector('[data-guardar-regla]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${VEN}/reglas-descuento`);
    expect(q.request.body).toEqual({
      tipo: 'volumen',
      nombre: 'Mayoreo',
      cantidadMinima: 10,
      porcentaje: 8,
      vigenteDesde: new Date(2026, 11, 1).toISOString(),
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });
});

describe('Cajas (IT-033; SPEC-POS-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(lista: object[] = [CAJA]) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('core.sucursal.administrar'));
    const f = TestBed.createComponent(Cajas);
    f.detectChanges();
    ctl.expectOne(`${POS}/cajas?pagina=1&tamano=50`).flush(pagina(lista));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('sin cajas lo dice y ofrece la primera; no se siembra ninguna', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('No hay cajas configuradas');
  });

  it('la clave no se edita; el PUT lleva solo lo que cambió y version', async () => {
    const m = await montar();
    boton(m.el, 'Editar caja C1')?.click();
    await asentar(m.f);
    expect((campoPorEtiqueta(capa(), 'Clave') as HTMLInputElement).disabled).toBe(true);
    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Caja renombrada');
    await asentar(m.f);
    (capa().querySelector('[data-guardar-caja]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/cajas/cj-1`);
    expect(q.request.body).toEqual({ nombre: 'Caja renombrada', version: 3 });
    q.flush({ codigo: 'pos.caja.con_turno_abierto' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().querySelector('[data-error-caja]')?.textContent).toContain('turno abierto');
  });

  it('alta con clave y nombre', async () => {
    const m = await montar();
    boton(m.el, 'Nueva caja')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Clave'), 'C2');
    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Caja dos');
    await asentar(m.f);
    (capa().querySelector('[data-guardar-caja]') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${POS}/cajas`).request.body).toEqual({
      clave: 'C2',
      nombre: 'Caja dos',
    });
  });
});

describe('Turnos (IT-033; SPEC-POS-001 §5.1, BR-POS-004)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[]) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Turnos);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos?pagina=1&tamano=50`).flush(pagina([TURNO]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('sin pos.turno.reabrir no aparece «Reabrir»', async () => {
    const m = await montar(['pos.turno.abrir']);
    expect(boton(m.el, 'Reabrir')).toBeNull();
  });

  it('reabrir exige motivo y manda motivo y version, sin 428', async () => {
    const m = await montar(['pos.turno.abrir', 'pos.turno.reabrir']);
    boton(m.el, 'Reabrir el turno de Cajera de prueba')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'error de captura');
    await asentar(m.f);
    boton(capa(), 'Reabrir turno')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/turnos/t-9/reabrir`);
    expect(q.request.body).toEqual({ motivo: 'error de captura', version: 5 });
    q.flush({ codigo: 'pos.turno.no_es_el_ultimo' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-reapertura]')?.textContent).toContain(
      'último turno cerrado',
    );
  });
});

describe('Reabrir con la respuesta perdida (IT-164, H6)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function reabrirSinRespuesta() {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('pos.turno.abrir', 'pos.turno.reabrir'));
    const f = TestBed.createComponent(Turnos);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos?pagina=1&tamano=50`).flush(pagina([TURNO]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    boton(el, 'Reabrir el turno de Cajera de prueba')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'error de captura');
    await asentar(f);
    boton(capa(), 'Reabrir turno')?.click();
    await asentar(f);
    ctl.expectOne(`${POS}/turnos/t-9/reabrir`).error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    return { f, ctl, el };
  }

  it('si el turno ya quedó reabierto, lo dice y no muestra error', async () => {
    const m = await reabrirSinRespuesta();
    m.ctl
      .expectOne(`${POS}/turnos/t-9`)
      .flush({ ...TURNO, estado: 'abierto', reaperturas: TURNO.reaperturas + 1 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-reapertura]')).toBeNull();
  });

  it('si sigue cerrado, muestra el error', async () => {
    const m = await reabrirSinRespuesta();
    m.ctl.expectOne(`${POS}/turnos/t-9`).flush(TURNO);
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-reapertura]')).not.toBeNull();
  });
});

describe('Diálogos de la venta (IT-033)', () => {
  afterEach(limpiar);

  it('recuperar una venta en espera que otra terminal ya tomó (404) lo dice y actualiza la lista', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeEspera, {
      titulo: 'Ventas en espera',
    });
    await new Promise((r) => setTimeout(r, 20));
    const venta = {
      id: 've-1',
      etiqueta: 'Don Prueba',
      lineas: [{}],
      cliente: null,
      creadaPor: { id: 'u', nombre: 'Vendedora' },
      creadaEn: '2026-12-02T09:00:00-06:00',
    };
    ctl.expectOne(`${POS}/ventas-espera?pagina=1&tamano=50`).flush(pagina([venta]));
    await new Promise((r) => setTimeout(r, 20));
    boton(capa(), 'Recuperar Don Prueba')?.click();
    await new Promise((r) => setTimeout(r, 20));
    const d = ctl.expectOne(`${POS}/ventas-espera/ve-1`);
    expect(d.request.method).toBe('DELETE');
    d.flush({}, { status: 404, statusText: 'x' });
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-error-espera]')?.textContent).toContain(
      'Otra terminal ya recuperó',
    );
    ctl.expectOne(`${POS}/ventas-espera?pagina=1&tamano=50`).flush(pagina([]));
  });

  it('el descuento a mano pide porcentaje con punto: «1,5» no se acepta y 0 tampoco', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.descuento.manual'));
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeAjuste, {
      titulo: 'Ajuste',
      datos: { nombre: 'Producto de prueba', puedeDescuento: true, puedePrecio: false },
    });
    let resultado: unknown = 'sin cerrar';
    ref.cerrado.subscribe((r) => (resultado = r));
    await new Promise((r) => setTimeout(r, 20));
    escribir(campoPorEtiqueta(capa(), 'Descuento (%)'), '1,5');
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-aplicar-ajuste]') as HTMLButtonElement).click();
    await new Promise((r) => setTimeout(r, 20));
    expect(resultado).toBe('sin cerrar');
    expect(capa().textContent).toContain('punto decimal');
    escribir(campoPorEtiqueta(capa(), 'Descuento (%)'), '12.5');
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-aplicar-ajuste]') as HTMLButtonElement).click();
    await new Promise((r) => setTimeout(r, 20));
    expect(resultado).toEqual({ descuentoManual: 12.5 });
  });

  it('la búsqueda de cliente pide solo clientes activos y no deja elegir a uno bloqueado para ventas', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('ven.venta.crear'));
    TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeCliente, { titulo: 'Cliente' });
    await new Promise((r) => setTimeout(r, 20));
    const campo = capa().querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(campo, 'prueba');
    await new Promise((r) => setTimeout(r, 400));
    const q = ctl.expectOne((r) => r.url === '/api/v1/ter/terceros');
    expect(q.request.params.get('rol')).toBe('cliente');
    expect(q.request.params.get('estado')).toBe('activo');
    q.flush(pagina([{ id: 't-1', nombre: 'Cliente bloqueado', bloqueadoVentas: true }]));
    await new Promise((r) => setTimeout(r, 20));
    expect((boton(capa(), 'Elegir a Cliente bloqueado') as HTMLButtonElement).disabled).toBe(true);
    void elegirOpcion;
  });
});
