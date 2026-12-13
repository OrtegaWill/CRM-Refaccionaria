import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { Aceptacion } from './aceptacion';
import { TAL, configurarTaller, pag, permisosTal, RECEPCION, ORDEN } from './ayudas-de-prueba';
import { Configuracion } from './configuracion';
import { Diagnostico } from './diagnostico';
import { MisTrabajos } from './mis-trabajos';
import { PresupuestoDeOrden } from './presupuesto';
import { FotosDeIngreso } from './fotos';
import { Recepcion } from './recepcion';
import { Surtido } from './surtido';

const AVISO = 'Sin conexión con el servidor';
const ENTREGAS = `${TAL}/ordenes/o-1/lineas/l-1/entregas`;
const PENDIENTES = `${TAL}/surtido-pendiente`;
const FILA = {
  ordenId: 'o-1',
  folio: 'S-000001',
  estadoOrden: 'autorizada',
  unidad: { identificador: 'ECO-1', descripcion: 'Unidad de prueba' },
  tecnicoResponsable: { id: 't-1', nombre: 'Técnico Ficticio' },
  lineaId: 'l-1',
  conceptoId: 'c-9',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidadMedida: 'Pieza',
  almacenId: 'a-1',
  autorizada: 4,
  consumida: 0,
  noRequerida: 0,
  pendiente: 4,
  reservada: 4,
  porSurtir: 4,
  disponible: 4,
  solicitadaEn: null,
  solicitadaPor: null,
  nota: null,
};

/** El servidor de la sucursal deja de contestar (`false`) o vuelve (`true`). */
async function servidor(
  ctl: HttpTestingController,
  f: ComponentFixture<unknown>,
  responde: boolean,
) {
  const p = TestBed.inject(ConexionServicio).verificar();
  const r = ctl.expectOne(`${API}/core/salud`);
  if (responde) r.flush({ estado: 'ok', servidor: 'sucursal', baseDatos: 'ok' });
  else r.error(new ProgressEvent('error'));
  await p;
  await asentar(f);
}
const boton = (el: HTMLElement, selector: string) => el.querySelector<HTMLButtonElement>(selector)!;
async function pulsar(f: ComponentFixture<unknown>, selector: string) {
  boton(f.nativeElement as HTMLElement, selector).click();
  await asentar(f);
}

async function surtido() {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.refaccion.entregar'));
  const f = TestBed.createComponent(Surtido);
  f.detectChanges();
  ctl.expectOne((r) => r.url === PENDIENTES).flush(pag([FILA]));
  await asentar(f);
  await pulsar(f, '[data-elegir]');
  ctl
    .expectOne((r) => r.url === `${TAL}/ordenes/o-1/asignaciones`)
    .flush(
      pag([
        {
          id: 'as-1',
          papel: 'responsable',
          tecnico: { id: 't-1', nombre: 'Técnico Ficticio' },
          hasta: null,
        },
      ]),
    );
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  escribir(el.querySelector('[data-cantidad]'), '1.5');
  await asentar(f);
  return { f, ctl, el };
}

describe('Sin conexión con el servidor en taller (IT-566; SPEC-TAL-003 §11, FR-TAL-048)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
  });

  it('bloquea lo que escribe, lo dice y conserva lo capturado; al volver se habilita', async () => {
    const m = await surtido();
    expect(m.el.querySelector('[data-sin-conexion]')).toBeNull();
    await servidor(m.ctl, m.f, false);
    expect(m.el.querySelector('[data-sin-conexion]')!.textContent).toContain(AVISO);
    expect(boton(m.el, '[data-entregar]').disabled).toBe(true);
    // Ni forzando el formulario sale nada.
    m.el.querySelector<HTMLFormElement>('[data-panel-entrega]')!.requestSubmit();
    await asentar(m.f);
    m.ctl.expectNone(ENTREGAS);
    expect(m.el.querySelector<HTMLInputElement>('[data-cantidad]')!.value).toBe('1.5');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await servidor(m.ctl, m.f, true);
    expect(m.el.querySelector('[data-sin-conexion]')).toBeNull();
    expect(boton(m.el, '[data-entregar]').disabled).toBe(false);
    expect(m.el.querySelector<HTMLInputElement>('[data-cantidad]')!.value).toBe('1.5');
  });

  it('«sin internet» con el servidor arriba no bloquea', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);
    const m = await surtido();
    await servidor(m.ctl, m.f, true);
    expect(TestBed.inject(ConexionServicio).estado()).toBe('sin-internet');
    expect(m.el.querySelector('[data-sin-conexion]')).toBeNull();
    expect(boton(m.el, '[data-entregar]').disabled).toBe(false);
  });

  it('un envío sin respuesta no se repite sin servidor y después sale con el mismo cuerpo y clave', async () => {
    const m = await surtido();
    await pulsar(m.f, '[data-entregar]');
    const primero = m.ctl.expectOne(ENTREGAS);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    await servidor(m.ctl, m.f, false);
    expect(boton(m.el, '[data-repetir-envio]').disabled).toBe(true);
    await pulsar(m.f, '[data-repetir-envio]');
    m.ctl.expectNone(ENTREGAS);
    await servidor(m.ctl, m.f, true);
    await pulsar(m.f, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(ENTREGAS);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    expect(segundo.request.body).toEqual(primero.request.body);
  });

  it('recepción: no guarda borrador ni abre sin servidor, y lo capturado sigue', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.abrir', 'tal.orden.consultar'));
    const f = TestBed.createComponent(Recepcion);
    f.detectChanges();
    ctl.expectOne((r) => r.url.startsWith(`${TAL}/listas-verificacion`)).flush(pag([]));
    ctl.expectOne(`${TAL}/recepciones-borrador`).flush([]);
    await asentar(f);
    const c = f.componentInstance as unknown as {
      poner(campo: string, valor: string): void;
      ir(paso: string): Promise<void>;
      captura(): { motivo: string };
    };
    c.poner('clienteId', 'c-1');
    c.poner('unidadId', 'u-1');
    c.poner('motivo', 'Ruido al frenar');
    await servidor(ctl, f, false);
    await c.ir('revisar');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    ctl.expectNone((r) => r.method !== 'GET');
    expect(el.querySelector('[data-sin-conexion]')!.textContent).toContain(AVISO);
    expect(boton(el, '[data-abrir]').disabled).toBe(true);
    expect(c.captura().motivo).toBe('Ruido al frenar');
    await servidor(ctl, f, true);
    expect(boton(el, '[data-abrir]').disabled).toBe(false);
  });

  it('fotografías: sin servidor quedan pendientes y después se suben', async () => {
    const ctl = configurarTaller('o-1', [
      {
        provide: CODIFICADOR_DE_FOTOS,
        useValue: {
          decodificar: async () => ({ ancho: 800, alto: 600 }),
          aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8, 0xff, 0xd9])]),
        },
      },
    ]);
    await conSesion(ctl, permisosTal('tal.orden.abrir'));
    const f = TestBed.createComponent(FotosDeIngreso);
    f.componentRef.setInput('ordenId', 'o-1');
    await asentar(f);
    await servidor(ctl, f, false);
    const el = f.nativeElement as HTMLElement;
    const campo = el.querySelector<HTMLInputElement>('[data-fotos]')!;
    Object.defineProperty(campo, 'files', {
      configurable: true,
      value: [new File([new Uint8Array(5)], 'frente.png', { type: 'image/png' })],
    });
    campo.dispatchEvent(new Event('change'));
    await asentar(f);
    ctl.expectNone(`${API}/core/archivos`);
    expect(el.querySelector('[data-foto="pendiente"]')!.textContent).toContain(AVISO);
    expect(boton(el, '[data-reintentar-todas]').disabled).toBe(true);
    await servidor(ctl, f, true);
    await pulsar(f, '[data-reintentar-todas]');
    ctl.expectOne(`${API}/core/archivos`);
  });

  it('aceptación: sin servidor no se registra y el motivo escrito sigue', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.abrir'));
    const f = TestBed.createComponent(Aceptacion);
    f.componentRef.setInput('ordenId', 'o-1');
    await asentar(f);
    ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
    const c = f.componentInstance as unknown as {
      elegir(modo: string): void;
      motivo: { set(v: string): void; (): string };
      enviar(): Promise<void>;
    };
    c.elegir('motivo');
    c.motivo.set('No está presente');
    await servidor(ctl, f, false);
    expect(boton(f.nativeElement as HTMLElement, '[data-aceptar]').disabled).toBe(true);
    await c.enviar();
    ctl.expectNone((r) => r.method === 'POST');
    expect(c.motivo()).toBe('No está presente');
  });

  it('configuración: sin servidor no se guardan los campos obligatorios', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.asignacion.administrar'));
    const f = TestBed.createComponent(Configuracion);
    f.detectChanges();
    ctl.match((r) => r.method === 'GET').forEach((r) => r.flush(pag([])));
    await asentar(f);
    await servidor(ctl, f, false);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-sin-conexion]')!.textContent).toContain(AVISO);
    const c = f.componentInstance as unknown as {
      tipoCampos: { set(v: string): void };
      guardarCampos(): Promise<void>;
    };
    c.tipoCampos.set('t-1');
    await c.guardarCampos();
    ctl.expectNone((r) => r.method !== 'GET');
  });

  it('presupuesto: presentar, retirar y guardar la línea quedan bloqueados', async () => {
    const ctl = configurarTaller();
    await conSesion(
      ctl,
      permisosTal('tal.orden.consultar', 'tal.importe.consultar', 'tal.presupuesto.elaborar'),
    );
    const f = TestBed.createComponent(PresupuestoDeOrden);
    f.componentRef.setInput('orden', { ...ORDEN, estado: 'enDiagnostico' });
    await asentar(f);
    const version = {
      id: 'p-1',
      version: 1,
      esComplementario: false,
      estado: 'borrador',
      vencido: false,
      moneda: 'MXN',
      subtotal: 500,
      descuentoTotal: 0,
      impuestos: 80,
      total: 580,
      advertencias: [],
      ordenVersion: 1,
      lineas: [
        {
          id: 'l-1',
          numero: 1,
          tipo: 'refaccion',
          libre: false,
          codigo: 'BAL-1',
          descripcion: 'Balata ficticia',
          unidad: { clave: 'pza', nombre: 'Pieza' },
          cantidades: { presupuestada: 1, autorizada: 0, reservada: 0, porSurtir: 0 },
          estado: 'propuesta',
          precioLista: 500,
          precioAplicado: 500,
          descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
          importe: 500,
        },
      ],
    };
    ctl.expectOne(`${TAL}/ordenes/o-1/presupuestos`).flush({ elementos: [version] });
    await asentar(f);
    ctl.expectOne(`${TAL}/ordenes/o-1/presupuestos/1`).flush(version);
    await asentar(f);
    await pulsar(f, '[data-editar-linea]');
    ctl.match((r) => r.method === 'GET').forEach((r) => r.flush({ elementos: [] }));
    await servidor(ctl, f, false);
    const el = f.nativeElement as HTMLElement;
    for (const s of ['[data-presentar]', '[data-retirar-linea]', '[data-guardar-linea]'])
      expect(boton(el, s).disabled, s).toBe(true);
  });

  it('diagnóstico: guardar el hallazgo queda bloqueado y lo escrito sigue', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.diagnostico.registrar'));
    const f = TestBed.createComponent(Diagnostico);
    f.componentRef.setInput('orden', { ...ORDEN, estado: 'enDiagnostico' });
    await asentar(f);
    ctl.expectOne(`${TAL}/ordenes/o-1/hallazgos`).flush({ elementos: [] });
    await asentar(f);
    const c = f.componentInstance as unknown as { abrir(h: null): void };
    c.abrir(null);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    escribir(el.querySelector('#descripcion-hallazgo'), 'Fuga ficticia');
    await servidor(ctl, f, false);
    expect(boton(el, '[data-guardar-hallazgo]').disabled).toBe(true);
    expect(el.querySelector<HTMLInputElement>('#descripcion-hallazgo')!.value).toBe(
      'Fuga ficticia',
    );
  });

  it('mis trabajos: comenzar, pausar y comenzar, y guardar quedan bloqueados', async () => {
    const trabajo = {
      id: 'a-1',
      ordenId: 'o-1',
      folio: 'S-000001',
      unidad: { identificador: 'ECO-1', descripcion: 'Unidad de prueba' },
      clase: 'trabajo',
      descripcion: 'Trabajo ficticio',
      estado: 'pendiente',
      estadoOrden: 'autorizada',
      fechaPrometida: null,
      tiempoEstimadoMin: null,
      minutosReales: 0,
      tramoAbiertoDesde: null,
      refaccionesPendientes: 0,
      version: 1,
    };
    const corriendo = {
      ...trabajo,
      id: 'a-2',
      estado: 'enCurso',
      tramoAbiertoDesde: '2026-12-06T10:00:00Z',
    };
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.actividad.registrar'));
    const f = TestBed.createComponent(MisTrabajos);
    await asentar(f);
    ctl.expectOne((r) => r.url === `${TAL}/mis-actividades`).flush(pag([trabajo, corriendo]));
    await asentar(f);
    await pulsar(f, '[data-comenzar]');
    await pulsar(f, '[data-terminar]');
    await servidor(ctl, f, false);
    const el = f.nativeElement as HTMLElement;
    expect(boton(el, '[data-comenzar]').disabled).toBe(true);
    expect(boton(el, '[data-guardar]').disabled).toBe(true);
    await servidor(ctl, f, true);
    await pulsar(f, '[data-comenzar]');
    await servidor(ctl, f, false);
    expect(boton(el, '[data-pausar-y-comenzar]').disabled).toBe(true);
  });
});
