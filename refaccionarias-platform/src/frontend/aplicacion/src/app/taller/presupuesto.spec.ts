import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ENTORNO } from '@nucleo';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { LineaFormulario } from './linea-formulario';
import { PresupuestoDeOrden } from './presupuesto';

const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  id: 'l-1',
  numero: 1,
  tipo: 'refaccion',
  libre: false,
  conceptoId: 'c-9',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidad: { clave: 'pza', nombre: 'Pieza' },
  cantidades: { presupuestada: 0.3, autorizada: 0, reservada: 0, porSurtir: 0 },
  estado: 'propuesta',
  almacenId: 'a-1',
  existencia: { disponible: 0.1 },
  precioLista: 500,
  precioAplicado: 500,
  descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
  importe: 500,
  tecnicoId: null,
  tiempoEstimadoMin: null,
  hallazgoId: null,
};
const BORRADOR = {
  id: 'p-1',
  version: 1,
  esComplementario: false,
  estado: 'borrador',
  vencido: false,
  vigenteHasta: null,
  moneda: 'MXN',
  subtotal: 500,
  descuentoTotal: 0,
  impuestos: 80,
  total: 580,
  observaciones: null,
  lineas: [LINEA],
  advertencias: [],
  huella: null,
  enviadoEn: null,
  ordenVersion: 1,
};
const resumen = (p: object) => ({ ...p, lineas: undefined });
const TODOS = [
  'tal.orden.consultar',
  'tal.importe.consultar',
  'tal.presupuesto.elaborar',
  'tal.presupuesto.registrar_autorizacion',
];

async function montar(
  versiones: (typeof BORRADOR)[] = [BORRADOR],
  estado = 'enDiagnostico',
  permisos = TODOS,
  modulosDeLaPc?: string[],
) {
  const ctl = configurarTaller();
  if (modulosDeLaPc) {
    const inicio = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await inicio;
    ctl
      .expectOne(`${API}/core/sesiones/permisos`)
      .flush({ permisos: permisosTal(...permisos), modulosDeLaPc });
    await Promise.resolve();
  } else await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(PresupuestoDeOrden);
  f.componentRef.setInput('orden', { ...ORDEN, estado });
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: versiones.map(resumen) });
  await asentar(f);
  const ultima = versiones.at(-1);
  if (ultima) {
    ctl.expectOne(`${BASE}/presupuestos/${ultima.version}`).flush(ultima);
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}
const pulsar = async (m: Awaited<ReturnType<typeof montar>>, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};

describe('Presupuesto (IT-534; SPEC-TAL-002 §6.1 puntos 4 y 7; AC-TAL-15, AC-TAL-16)', () => {
  afterEach(() => limpiar());

  it('muestra los importes del servidor y el faltante exacto (0.3 - 0.1 = 0.2)', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-faltante]')!.textContent).toContain('Faltan 0.2');
    expect(m.el.querySelector('[data-total]')!.textContent).toContain('$580.00');
    expect(m.el.textContent).toContain('Presentar al cliente por $580.00');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin presupuesto: crea la versión con cuerpo exacto; complementaria en proceso', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('Todavía no hay presupuesto');
    await pulsar(m, '[data-crear]');
    const r = m.ctl.expectOne(`${BASE}/presupuestos`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      presupuestoId: cuerpo['presupuestoId'],
      esComplementario: false,
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.avisos).toEqual([2]);
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar([], 'enProceso');
    await pulsar(c, '[data-crear]');
    const q = c.ctl.expectOne(`${BASE}/presupuestos`);
    expect((q.request.body as Record<string, unknown>)['esComplementario']).toBe(true);
  });

  it('agregar línea: busca el concepto, rechaza la coma y manda el cuerpo exacto', async () => {
    const m = await montar();
    await pulsar(m, '[data-agregar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    escribir(m.el.querySelector('#buscar-concepto'), 'balata');
    await pulsar(m, '[data-buscar-boton]');
    const q = m.ctl.expectOne((x) => x.url === `${API}/cat/conceptos`);
    expect(q.request.params.get('tipo')).toBe('producto');
    expect(q.request.params.get('estado')).toBe('activo');
    expect(q.request.params.get('q')).toBe('balata');
    q.flush({ datos: [{ id: 'c-9', codigo: 'BAL-1', nombre: 'Balata ficticia' }], total: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-resultado="c-9"]');
    escribir(campoPorEtiqueta(m.el, 'Cantidad'), '1,5');
    await asentar(m.f);
    await pulsar(m, '[data-guardar-linea]');
    expect(m.el.textContent).toContain('punto decimal');
    m.ctl.expectNone(`${BASE}/lineas`);
    escribir(campoPorEtiqueta(m.el, 'Cantidad'), '1.5');
    await asentar(m.f);
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      lineaId: cuerpo['lineaId'],
      tipo: 'refaccion',
      conceptoId: 'c-9',
      cantidad: 1.5,
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);
    expect(m.avisos).toEqual([2]);
    expect(m.el.querySelector('[data-formulario-linea]')).toBeNull();
  });

  it('AC-1120-1: «Buscar por vehículo» con AUT y vehículo: el POST de la línea lleva el conceptoId elegido', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      ...TODOS,
      'cat.producto.consultar',
      'ter.unidad.administrar',
    ]);
    (TestBed.inject(ENTORNO) as { banderas?: Record<string, boolean> }).banderas = { aut: true };
    await pulsar(m, '[data-agregar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl
      .expectOne(`${API}/aut/unidades/u-1/vehiculo`)
      .flush({ unidadId: 'u-1', configuracionId: 'cfg-7', configuracion: null, version: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-por-vehiculo-abrir]');
    const q = m.ctl.expectOne((x) => x.url === `${API}/aut/configuraciones/cfg-7/partes`);
    q.flush({
      datos: [
        {
          conceptoId: 'c-77',
          codigo: 'FIL-7',
          nombre: 'Filtro ficticio',
          compatibilidad: 'aplica',
          tipoOpcion: 'original',
        },
      ],
      pagina: 1,
      tamano: 20,
      total: 1,
    });
    await asentar(m.f);
    await pulsar(m, '[data-por-vehiculo-resultado="c-77"]');
    expect(m.el.querySelector('[data-concepto-elegido]')!.textContent).toContain('FIL-7');
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas`);
    expect((r.request.body as Record<string, unknown>)['conceptoId']).toBe('c-77');
    r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);
  });

  it('AC-1120-2: con la bandera aut apagada no hay opción ni petición a /aut', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      ...TODOS,
      'cat.producto.consultar',
      'ter.unidad.administrar',
    ]);
    await pulsar(m, '[data-agregar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectNone((x) => x.url.startsWith(`${API}/aut`));
    expect(m.el.querySelector('[data-por-vehiculo-abrir]')).toBeNull();
  });

  it('AC-1120-3: la compatibilidad «verificar» se enseña con texto; nula, nada', async () => {
    const m = await montar([
      {
        ...BORRADOR,
        lineas: [
          { ...LINEA, compatibilidad: 'verificar' } as typeof LINEA,
          { ...LINEA, id: 'l-2', numero: 2, compatibilidad: null } as typeof LINEA,
        ],
      },
    ]);
    const una = m.el.querySelector('[data-linea="l-1"] [data-compatibilidad]');
    expect(una!.textContent).toContain('Verificar compatibilidad');
    expect(m.el.querySelector('[data-linea="l-2"] [data-compatibilidad]')).toBeNull();
  });

  it('editar: precarga el descuento manual aunque se aplicó otro y lo reenvía (IT-540)', async () => {
    const linea = {
      ...LINEA,
      descuento: { tipo: 'cliente', porcentaje: 5, monto: 7.5 },
      descuentoManual: 3,
    };
    const m = await montar([{ ...BORRADOR, lineas: [linea] }]);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1`);
    expect(r.request.body).toEqual({
      lineaId: 'l-1',
      tipo: 'refaccion',
      conceptoId: 'c-9',
      cantidad: 0.3,
      descuentoManual: 3,
      almacenId: 'a-1',
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);
  });

  const TECNICOS = `${TAL}/tecnicos`;
  const ALMACENES = `${API}/inv/almacenes`;
  const DOS_ALMACENES = {
    datos: [
      { id: 'a-1', clave: 'MOS', nombre: 'Mostrador ficticio', tipo: 'vendible', activo: true },
      { id: 'a-2', clave: 'TLL', nombre: 'Taller ficticio', tipo: 'vendible', activo: true },
    ],
    pagina: 1,
    tamano: 200,
    total: 2,
  };
  const DOS_TECNICOS = {
    datos: [
      { id: 't-1', usuario: { id: 'u-8', nombre: 'Tecnica Ficticia' }, activo: true, version: 1 },
      { id: 't-2', usuario: { id: 'u-9', nombre: 'Tecnico Ficticio' }, activo: true, version: 1 },
    ],
    pagina: 1,
    tamano: 200,
    total: 2,
  };
  type Montado = Awaited<ReturnType<typeof montar>>;
  const elegirEn = async (m: Montado, selector: string, valor: string) => {
    const campo = m.el.querySelector<HTMLSelectElement>(selector)!;
    campo.value = valor;
    campo.dispatchEvent(new Event('change'));
    await asentar(m.f);
  };
  const elegirDelCatalogo = async (m: Montado, manejaExistencias: boolean) => {
    escribir(m.el.querySelector('#buscar-concepto'), 'balata');
    await pulsar(m, '[data-buscar-boton]');
    m.ctl
      .expectOne((x) => x.url === `${API}/cat/conceptos`)
      .flush({
        datos: [{ id: 'c-9', codigo: 'BAL-1', nombre: 'Balata ficticia', manejaExistencias }],
        total: 1,
      });
    await asentar(m.f);
    await pulsar(m, '[data-resultado="c-9"]');
  };
  const guardado = async (m: Montado, url = `${BASE}/lineas`) => {
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(url);
    return { r, cuerpo: r.request.body as Record<string, unknown> };
  };
  const agregar = async (m: Montado) => {
    await pulsar(m, '[data-agregar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
  };

  it('AC-1121-1: con tal.asignacion.administrar, el técnico elegido va en el POST y el PUT', async () => {
    const permisos = [...TODOS, 'tal.asignacion.administrar'];
    const m = await montar([BORRADOR], 'enDiagnostico', permisos);
    await agregar(m);
    const q = m.ctl.expectOne((x) => x.url === TECNICOS);
    expect(q.request.params.get('activo')).toBe('true');
    q.flush(DOS_TECNICOS);
    await asentar(m.f);
    await elegirDelCatalogo(m, true);
    const campo = m.el.querySelector<HTMLSelectElement>('[data-tecnico]')!;
    expect(campo.options[0].textContent).toContain('Sin técnico');
    expect(campo.value).toBe('');
    await elegirEn(m, '[data-tecnico]', 't-2');
    expect(await violacionesAxe(m.el)).toEqual([]);
    const alta = await guardado(m);
    expect(alta.cuerpo['tecnicoId']).toBe('t-2');
    alta.r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);

    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectOne((x) => x.url === TECNICOS).flush(DOS_TECNICOS);
    await asentar(m.f);
    await elegirEn(m, '[data-tecnico]', 't-1');
    const cambio = await guardado(m, `${BASE}/lineas/l-1`);
    expect(cambio.cuerpo['tecnicoId']).toBe('t-1');
    cambio.r.flush({ ...BORRADOR, ordenVersion: 3 });
    await asentar(m.f);
  });

  it('AC-1121-2: sin permisos no se piden listas y el PUT reenvía técnico y almacén previos', async () => {
    const m = await montar([{ ...BORRADOR, lineas: [{ ...LINEA, tecnicoId: 't-9' } as never] }]);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectNone((x) => x.url === TECNICOS || x.url === ALMACENES);
    expect(m.el.querySelector('[data-tecnico]')).toBeNull();
    expect(m.el.querySelector('[data-almacen]')).toBeNull();
    const { cuerpo } = await guardado(m, `${BASE}/lineas/l-1`);
    expect(cuerpo['tecnicoId']).toBe('t-9');
    expect(cuerpo['almacenId']).toBe('a-1');
  });

  it('AC-1121-2: con permiso de INV pero sin el módulo inv en la PC no hay selector ni se pide', async () => {
    const permisos = [...TODOS, 'inv.existencia.consultar'];
    const m = await montar([BORRADOR], 'enDiagnostico', permisos, ['tal', 'cat', 'ter']);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectNone((x) => x.url === ALMACENES);
    expect(m.el.querySelector('[data-almacen]')).toBeNull();
    const { cuerpo } = await guardado(m, `${BASE}/lineas/l-1`);
    expect(cuerpo['almacenId']).toBe('a-1');
  });

  it('AC-1121-3: al cambiar a un concepto sin existencias no se reenvía el almacén previo', async () => {
    const permisos = [...TODOS, 'inv.existencia.consultar'];
    const m = await montar([BORRADOR], 'enDiagnostico', permisos);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectOne((x) => x.url === ALMACENES).flush(DOS_ALMACENES);
    await asentar(m.f);
    // Al editar, la pantalla no ofrece «Cambiar»: se cambia el concepto en el formulario mismo.
    const formulario = m.f.debugElement.query(By.directive(LineaFormulario)).componentInstance;
    formulario['elegir']({
      id: 'c-8',
      codigo: 'SIN-1',
      nombre: 'Ficticio',
      manejaExistencias: false,
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-almacen]')).toBeNull();
    const { cuerpo } = await guardado(m, `${BASE}/lineas/l-1`);
    expect(cuerpo['conceptoId']).toBe('c-8');
    expect('almacenId' in cuerpo).toBe(false);
  });

  it('AC-1121-3: refacción con existencias: lista los activos; sin elegir no manda almacenId', async () => {
    const permisos = [...TODOS, 'inv.existencia.consultar'];
    const m = await montar([BORRADOR], 'enDiagnostico', permisos);
    await agregar(m);
    const q = m.ctl.expectOne((x) => x.url === ALMACENES);
    expect(q.request.params.get('activo')).toBe('true');
    q.flush(DOS_ALMACENES);
    await asentar(m.f);
    await elegirDelCatalogo(m, true);
    const campo = m.el.querySelector<HTMLSelectElement>('[data-almacen]')!;
    expect([...campo.options].map((o) => o.value)).toEqual(['', 'a-1', 'a-2']);
    expect(await violacionesAxe(m.el)).toEqual([]);
    const sinElegir = await guardado(m);
    expect('almacenId' in sinElegir.cuerpo).toBe(false);
    sinElegir.r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);

    await agregar(m);
    m.ctl.expectOne((x) => x.url === ALMACENES).flush(DOS_ALMACENES);
    await asentar(m.f);
    await elegirDelCatalogo(m, true);
    await elegirEn(m, '[data-almacen]', 'a-2');
    const elegido = await guardado(m);
    expect(elegido.cuerpo['almacenId']).toBe('a-2');
    elegido.r.flush({ ...BORRADOR, ordenVersion: 3 });
    await asentar(m.f);
  });

  it('AC-1121-3: en mano de obra y en lo que no maneja existencias no hay selector', async () => {
    const permisos = [...TODOS, 'inv.existencia.consultar'];
    const m = await montar([BORRADOR], 'enDiagnostico', permisos);
    await agregar(m);
    m.ctl.expectOne((x) => x.url === ALMACENES).flush(DOS_ALMACENES);
    await asentar(m.f);
    await elegirDelCatalogo(m, false);
    expect(m.el.querySelector('[data-almacen]')).toBeNull();
    boton(m.el, 'Mano de obra')!.click();
    await asentar(m.f);
    await elegirDelCatalogo(m, true);
    expect(m.el.querySelector('[data-concepto-elegido]')).not.toBeNull();
    expect(m.el.querySelector('[data-almacen]')).toBeNull();
  });

  it('AC-1121-3: una parte elegida por vehículo pregunta a CAT si maneja existencias', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      ...TODOS,
      'cat.producto.consultar',
      'ter.unidad.administrar',
      'inv.existencia.consultar',
    ]);
    (TestBed.inject(ENTORNO) as { banderas?: Record<string, boolean> }).banderas = { aut: true };
    await agregar(m);
    m.ctl.expectOne((x) => x.url === ALMACENES).flush(DOS_ALMACENES);
    m.ctl
      .expectOne(`${API}/aut/unidades/u-1/vehiculo`)
      .flush({ unidadId: 'u-1', configuracionId: 'cfg-7', configuracion: null, version: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-por-vehiculo-abrir]');
    m.ctl
      .expectOne((x) => x.url === `${API}/aut/configuraciones/cfg-7/partes`)
      .flush({
        datos: [{ conceptoId: 'c-77', codigo: 'FIL-7', nombre: 'Filtro ficticio' }],
        pagina: 1,
        tamano: 20,
        total: 1,
      });
    await asentar(m.f);
    await pulsar(m, '[data-por-vehiculo-resultado="c-77"]');
    m.ctl.expectOne(`${API}/cat/conceptos/c-77`).flush({ id: 'c-77', manejaExistencias: true });
    await asentar(m.f);
    expect(m.el.querySelector('[data-almacen]')).not.toBeNull();
  });

  it('AC-1121-4: el 422 de almacén y el de técnico salen cada uno en su campo', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      ...TODOS,
      'tal.asignacion.administrar',
      'inv.existencia.consultar',
    ]);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    m.ctl.expectOne((x) => x.url === TECNICOS).flush(DOS_TECNICOS);
    m.ctl.expectOne((x) => x.url === ALMACENES).flush(DOS_ALMACENES);
    await asentar(m.f);
    const { r, cuerpo } = await guardado(m, `${BASE}/lineas/l-1`);
    expect(cuerpo['almacenId']).toBe('a-1');
    r.flush(
      {
        codigo: 'tal.dato_invalido',
        detalle: [
          { campo: 'almacenId', mensaje: 'Debe ser un almacén activo de la sucursal.' },
          { campo: 'tecnicoId', mensaje: 'Debe ser un técnico activo de la sucursal.' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const de = (id: string) => m.el.querySelector(`#${id}`)?.textContent;
    expect(de('error-almacen-linea')).toContain('almacén activo');
    expect(de('error-tecnico-linea')).toContain('técnico activo');
    expect(m.el.querySelector('[data-almacen]')!.getAttribute('aria-invalid')).toBe('true');
  });

  it('retirar una línea: DELETE con la versión de la orden', async () => {
    const m = await montar();
    await pulsar(m, '[data-retirar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1?version=1`);
    expect(r.request.method).toBe('DELETE');
    r.flush({ ...BORRADOR, lineas: [], total: 0, ordenVersion: 2 });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sin líneas');
    expect(m.el.querySelector<HTMLButtonElement>('[data-presentar]')!.disabled).toBe(true);
  });

  it('presentar manda el total visto; si cambió, enseña qué y pide presentar de nuevo', async () => {
    const m = await montar();
    await pulsar(m, '[data-presentar]');
    const r = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(r.request.body).toEqual({ totalEsperado: 580, version: 1 });
    r.flush(
      {
        codigo: 'tal.presupuesto.desactualizado',
        calculo: { ...BORRADOR, total: 696, lineas: [{ ...LINEA, importe: 600 }] },
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-desactualizado]')!.textContent!;
    expect(aviso).toContain('$500.00');
    expect(aviso).toContain('$600.00');
    expect(aviso).toContain('$696.00');
    m.ctl.expectNone(`${BASE}/presupuestos/1/enviar`);
    await pulsar(m, '[data-presentar]');
    const s = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(s.request.body).toEqual({ totalEsperado: 696, version: 1 });
    expect(s.request.headers.get('Idempotency-Key')).not.toBe(
      r.request.headers.get('Idempotency-Key'),
    );
  });

  it('respuesta perdida al presentar: se repite igual y nada más se puede escribir', async () => {
    const m = await montar();
    await pulsar(m, '[data-presentar]');
    const primero = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.f.componentInstance.porConfirmar()).toBe(true);
    expect(m.el.querySelector<HTMLButtonElement>('[data-presentar]')!.disabled).toBe(true);
    expect(m.el.querySelector<HTMLButtonElement>('[data-retirar-linea]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    expect(segundo.request.body).toEqual(primero.request.body);
    segundo.flush({ ...BORRADOR, estado: 'enviado', ordenVersion: 2 });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: [resumen(BORRADOR)] });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos/1`).flush({ ...BORRADOR, estado: 'enviado' });
    await asentar(m.f);
    expect(m.f.componentInstance.porConfirmar()).toBe(false);
    expect(boton(m.el, 'Autorización del cliente')).not.toBeNull();
  });

  it('409 de versión obsoleta: se vuelve a leer y no se reenvía', async () => {
    const m = await montar();
    await pulsar(m, '[data-retirar-linea]');
    m.ctl
      .expectOne(`${BASE}/lineas/l-1?version=1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(m.avisos).toEqual([null]);
    m.ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: [resumen(BORRADOR)] });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos/1`).flush(BORRADOR);
    await asentar(m.f);
    m.ctl.expectNone(`${BASE}/lineas/l-1?version=1`);
  });

  it('vencido: se avisa y no se puede autorizar; el principal enviado no se descarta', async () => {
    const m = await montar([{ ...BORRADOR, estado: 'enviado', vencido: true }], 'presupuestada');
    expect(m.el.querySelector('[data-aviso-vencido]')).not.toBeNull();
    expect(boton(m.el, 'Autorización del cliente')).toBeNull();
    expect(boton(m.el, 'Descartar versión')).toBeNull();
    expect(boton(m.el, 'Nueva versión')).not.toBeNull();
    expect(boton(m.el, 'Imprimir')).not.toBeNull();
  });

  it('sin permiso de elaborar ni de registrar, solo consulta', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      'tal.orden.consultar',
      'tal.importe.consultar',
    ]);
    expect(m.el.querySelector('[data-agregar-linea]')).toBeNull();
    expect(m.el.querySelector('[data-presentar]')).toBeNull();
    expect(m.el.querySelector('[data-crear]')).toBeNull();
    expect(boton(m.el, 'Imprimir')).not.toBeNull();
  });
});
