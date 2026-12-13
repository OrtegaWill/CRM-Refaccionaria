import { TestBed } from '@angular/core/testing';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, pag, permisosTal } from './ayudas-de-prueba';
import { CalidadDeLaOrden } from './calidad';

const URL = `${TAL}/ordenes/o-1/calidad`;
const EN_CALIDAD = {
  ...ORDEN,
  estado: 'enControlCalidad',
  acciones: ['registrarCalidad'],
  unidad: { ...ORDEN.unidad, tipoUnidadId: 't-1' },
  version: 7,
};
const punto = (id: string, numero: number, texto: string, obligatorio = true) => ({
  id,
  numero,
  texto,
  tipoRespuesta: 'si_no',
  obligatorio,
  activo: true,
});
const lista = (id: string, tipoUnidadId: string | null, puntos: object[], extra = {}) => ({
  id,
  nombre: `Lista ${id}`,
  momento: 'calidad',
  tipoUnidadId,
  activa: true,
  puntos,
  version: 1,
  ...extra,
});
const LISTAS = [
  lista('l-general', null, [punto('p-g', 1, 'Punto general')]),
  lista('l-tipo', 't-1', [punto('p-1', 1, 'Frenos sin ruido')]),
  lista('l-ingreso', 't-1', [punto('p-i', 1, 'De ingreso')], { momento: 'ingreso' }),
];
const asignacion = (id: string, nombre: string, hasta: string | null = null) => ({
  id: `a-${id}`,
  papel: 'responsable',
  tecnico: { id, nombre },
  hasta,
});

interface Opciones {
  listas?: object[];
  rondas?: object[];
  permisos?: string[];
  tramos?: object[];
}

async function montar(o: Opciones = {}) {
  const ctl = configurarTaller();
  const permisos = o.permisos ?? ['tal.orden.consultar', 'tal.calidad.liberar'];
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(CalidadDeLaOrden);
  f.componentRef.setInput('orden', EN_CALIDAD);
  const versiones: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => versiones.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(URL).flush({ elementos: o.rondas ?? [] });
  ctl.expectOne((r) => r.url === `${TAL}/listas-verificacion`).flush(pag(o.listas ?? LISTAS));
  ctl
    .expectOne((r) => r.url === `${TAL}/ordenes/o-1/asignaciones`)
    .flush(pag([asignacion('tec-1', 'Beto'), asignacion('tec-2', 'Retirado', '2026-12-01')]));
  ctl.expectOne(`${TAL}/ordenes/o-1/lineas`).flush({ elementos: [] });
  await asentar(f);
  if (permisos.includes('tal.asignacion.administrar')) {
    ctl
      .expectOne((r) => r.url === `${TAL}/tecnicos`)
      .flush(pag([{ id: 'tec-9', usuario: { id: 'u1', nombre: 'Ana' }, activo: true }]));
    ctl.expectOne(`${TAL}/ordenes/o-1/actividades`).flush({
      elementos: [
        { id: 'ac-1', clase: 'trabajo', tecnico: { id: 'tec-9' }, tramos: o.tramos ?? [] },
      ],
    });
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement, versiones };
}
type Montada = Awaited<ReturnType<typeof montar>>;

async function contestar(m: Montada, respuesta: 'Sí' | 'No') {
  const grupo = m.el.querySelector('[data-punto="p-1"]') as HTMLElement;
  boton(grupo, respuesta)!.click();
  await asentar(m.f);
}
async function pulsar(m: Montada, selector: string) {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
}
async function elegir(m: Montada, selector: string, valor: string) {
  const campo = m.el.querySelector(selector) as HTMLSelectElement;
  campo.value = valor;
  campo.dispatchEvent(new Event('change'));
  await asentar(m.f);
}
async function capturarRegreso(m: Montada) {
  await pulsar(m, '[data-regresar]');
  escribir(m.el.querySelector('[data-motivo]'), 'Sigue el ruido');
  escribir(m.el.querySelector('[data-descripcion-retrabajo]'), 'Ajustar balatas');
  await elegir(m, '[data-tecnico]', 'tec-1');
}
const registrado = (resultado: 'pasa' | 'noPasa') => ({
  controlId: 'x',
  ronda: 1,
  resultado,
  estadoOrden: resultado === 'pasa' ? 'enControlCalidad' : 'enProceso',
  acciones: [],
  version: 8,
});

describe('Control de calidad (IT-568 A; SPEC-TAL-004 §6.1 punto 4; BR-TAL-018, BR-TAL-020)', () => {
  afterEach(() => limpiar());

  it('usa la lista de calidad del tipo de unidad; sin datos, dos botones separados y axe', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Frenos sin ruido');
    expect(m.el.textContent).not.toContain('Punto general');
    expect(m.el.textContent).not.toContain('De ingreso');
    expect(boton(m.el, 'Pasa')).toBeDefined();
    expect(boton(m.el, 'Regresar a trabajo')).toBeDefined();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-regresar]');
    await pulsar(m, '[data-agregar-prueba]');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('BR-TAL-020: sin el punto obligatorio no sale nada y se señala en su campo', async () => {
    const m = await montar();
    await pulsar(m, '[data-pasa]');
    m.ctl.expectNone(URL);
    expect(m.el.querySelector('[data-punto="p-1"]')!.textContent).toContain(
      'El punto es obligatorio',
    );
    await contestar(m, 'No');
    await pulsar(m, '[data-pasa]');
    m.ctl.expectNone(URL);
    expect(m.el.textContent).toContain('Escriba una nota');
  });

  it('«Pasa» envía pasa, sin motivo ni retrabajos, y avisa la versión nueva', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    await pulsar(m, '[data-pasa]');
    const p = m.ctl.expectOne({ url: URL, method: 'POST' });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      controlId: expect.any(String),
      resultado: 'pasa',
      listaId: 'l-tipo',
      respuestas: [{ puntoId: 'p-1', respuesta: 'si' }],
      pruebas: [],
      retrabajos: [],
      version: 7,
    });
    p.flush(registrado('pasa'), { status: 201, statusText: 'Creado' });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ elementos: [] });
    await asentar(m.f);
    expect(m.versiones).toEqual([8]);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('pasó el control');
  });

  it('«Regresar a trabajo» envía noPasa con motivo y retrabajo al técnico asignado', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    await pulsar(m, '[data-regresar]');
    await pulsar(m, '[data-confirmar-regreso]');
    m.ctl.expectNone(URL);
    expect(m.el.textContent).toContain('El motivo es obligatorio');
    expect(m.el.textContent).not.toContain('Retirado');
    await pulsar(m, '[data-regresar]');
    await capturarRegreso(m);
    await pulsar(m, '[data-confirmar-regreso]');
    const p = m.ctl.expectOne({ url: URL, method: 'POST' });
    expect(p.request.body).toEqual({
      controlId: expect.any(String),
      resultado: 'noPasa',
      listaId: 'l-tipo',
      respuestas: [{ puntoId: 'p-1', respuesta: 'si' }],
      pruebas: [],
      motivo: 'Sigue el ruido',
      retrabajos: [
        { actividadId: expect.any(String), descripcion: 'Ajustar balatas', tecnicoId: 'tec-1' },
      ],
      version: 7,
    });
    p.flush(registrado('noPasa'), { status: 201, statusText: 'Creado' });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ elementos: [] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('regresó a trabajo');
  });

  it('respuesta perdida: se repite el mismo cuerpo con el mismo controlId y la misma clave', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    await pulsar(m, '[data-pasa]');
    const primera = m.ctl.expectOne({ url: URL, method: 'POST' });
    const cuerpo = primera.request.body;
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((m.el.querySelector('[data-pasa]') as HTMLButtonElement).disabled).toBe(true);
    await pulsar(m, '[data-repetir]');
    const segunda = m.ctl.expectOne({ url: URL, method: 'POST' });
    expect(segunda.request.body).toEqual(cuerpo);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush(registrado('pasa'), { status: 201, statusText: 'Creado' });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ elementos: [] });
  });

  it('sin servidor no se puede guardar; lo capturado sigue', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    const p = TestBed.inject(ConexionServicio).verificar();
    m.ctl.expectOne(`${API}/core/salud`).error(new ProgressEvent('error'));
    await p;
    await asentar(m.f);
    expect((m.el.querySelector('[data-pasa]') as HTMLButtonElement).disabled).toBe(true);
    await pulsar(m, '[data-regresar]');
    expect((m.el.querySelector('[data-confirmar-regreso]') as HTMLButtonElement).disabled).toBe(
      true,
    );
    expect(boton(m.el, 'Sí')!.getAttribute('aria-checked')).toBe('true');
  });

  it('409: relee, conserva la captura y no reenvía solo', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    escribir(m.el.querySelector('[data-observaciones]'), 'Probado en patio');
    await pulsar(m, '[data-pasa]');
    m.ctl
      .expectOne({ url: URL, method: 'POST' })
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflicto' });
    await asentar(m.f);
    m.ctl.expectOne({ url: URL, method: 'GET' }).flush({ elementos: [] });
    await asentar(m.f);
    m.ctl.expectNone({ url: URL, method: 'POST' });
    expect(m.versiones).toEqual([null]);
    expect((m.el.querySelector('[data-observaciones]') as HTMLTextAreaElement).value).toBe(
      'Probado en patio',
    );
  });

  it('BR-TAL-018: el 422 del servidor se muestra y la captura se conserva', async () => {
    const m = await montar();
    await contestar(m, 'Sí');
    await pulsar(m, '[data-pasa]');
    m.ctl
      .expectOne({ url: URL, method: 'POST' })
      .flush({ codigo: 'BR-TAL-018' }, { status: 422, statusText: 'Regla' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-envio]')!.textContent).toContain('BR-TAL-018');
    expect(boton(m.el, 'Sí')!.getAttribute('aria-checked')).toBe('true');
  });

  it('avisa al entrar si quien revisa trabajó en la orden, sin bloquear', async () => {
    const permisos = ['tal.orden.consultar', 'tal.calidad.liberar', 'tal.asignacion.administrar'];
    const sin = await montar({ permisos });
    expect(sin.el.querySelector('[data-trabajo-propio]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const con = await montar({ permisos, tramos: [{ id: 'tr-1' }] });
    expect(con.el.querySelector('[data-trabajo-propio]')).not.toBeNull();
    expect((con.el.querySelector('[data-pasa]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('con un «pasa» vigente solo ofrece regresar; muestra la ronda anterior', async () => {
    const m = await montar({
      rondas: [
        {
          controlId: 'c-1',
          ronda: 1,
          resultado: 'pasa',
          reviso: { id: 'u', nombre: 'Revisor Ficticio' },
          momento: '2026-12-13T10:00:00Z',
          respuestas: [],
          pruebas: [],
          retrabajos: [],
        },
      ],
    });
    expect(m.el.querySelector('[data-pasa]')).toBeNull();
    expect(m.el.querySelector('[data-ya-paso]')).not.toBeNull();
    expect(m.el.querySelector('[data-ronda]')!.textContent).toContain('Revisor Ficticio');
  });
});

describe('Cerrar revisión sin perder captura (IT-571 A; SPEC-TAL-001 FR-TAL-048)', () => {
  const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;
  const salidas = (m: Montada) => {
    const cerradas: void[] = [];
    m.f.componentInstance.cerrar.subscribe(() => cerradas.push(undefined));
    return cerradas;
  };
  afterEach(() => limpiar());

  it('FR-TAL-048: sin nada capturado «Cerrar revisión» cierra directo, sin diálogo', async () => {
    const m = await montar();
    const cerradas = salidas(m);
    await pulsar(m, '[data-cerrar-calidad]');
    expect(dialogo()).toBeNull();
    expect(cerradas.length).toBe(1);
  });

  it('FR-TAL-048: con respuestas capturadas pide confirmar; cancelar conserva y no cierra', async () => {
    const m = await montar();
    const cerradas = salidas(m);
    await contestar(m, 'Sí');
    await pulsar(m, '[data-cerrar-calidad]');
    expect(dialogo()).not.toBeNull();
    expect(cerradas.length).toBe(0);
    boton(dialogo()!, 'Cancelar')!.click();
    await asentar(m.f);
    expect(cerradas.length).toBe(0);
    expect(m.el.querySelector('[data-punto="p-1"]')).not.toBeNull();
  });

  it('FR-TAL-048: con observaciones capturadas, confirmar cierra y descarta', async () => {
    const m = await montar();
    const cerradas = salidas(m);
    escribir(m.el.querySelector('[data-observaciones]'), 'Ruido en frenos');
    await pulsar(m, '[data-cerrar-calidad]');
    expect(dialogo()).not.toBeNull();
    boton(dialogo()!, 'Cerrar y descartar')!.click();
    await asentar(m.f);
    expect(cerradas.length).toBe(1);
  });

  it('FR-TAL-048: con fotografías sin subir pide confirmar aunque no haya respuestas', async () => {
    const m = await montar();
    const cerradas = salidas(m);
    m.f.componentInstance.sinSubir.set(2);
    m.f.detectChanges();
    await pulsar(m, '[data-cerrar-calidad]');
    expect(dialogo()).not.toBeNull();
    expect(cerradas.length).toBe(0);
  });
});
