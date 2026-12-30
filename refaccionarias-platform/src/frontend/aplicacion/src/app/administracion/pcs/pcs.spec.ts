import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { Dispositivo } from '@nucleo/dispositivo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesionConPc,
  configurarConPc,
  contieneTexto,
  escribir,
  identidadDePrueba,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { SesionServicio } from '@nucleo';
import {
  AYUDA_METODO,
  AYUDA_PROTECCION,
  AYUDA_SUSPENDIDA,
  MENSAJE_AUTORIZAR_NOMBRE_REPETIDO,
  Pcs,
  horaDe,
} from './pcs';

const LISTA = `${API}/syn/dispositivos`;
const PERMISOS = [{ permiso: 'syn.dispositivo.administrar', limite: null }];
const base = {
  sucursalId: 'suc-1',
  descripcion: { navegador: 'Chrome 130', sistema: 'Windows' },
  version: 1,
  metodo: 'navegador' as const,
  proteccion: null,
  codigoVenceEn: null,
};
const PROPIA: Dispositivo = {
  ...base,
  id: 'pc-propia',
  nombre: 'Caja 1',
  tipo: 'caja',
  estado: 'activa',
  activadaEn: '2026-12-01T10:00:00Z',
  ultimaActividadEn: '2026-12-01T12:30:00Z',
};
const OTRA: Dispositivo = {
  ...PROPIA,
  id: 'pc-2',
  nombre: 'Mostrador 2',
  tipo: 'mostrador',
  ultimaActividadEn: null,
};
const SUSP: Dispositivo = {
  ...OTRA,
  id: 'pc-3',
  nombre: 'Almacén 1',
  tipo: 'almacen',
  estado: 'suspendida',
};
const PEND: Dispositivo = {
  ...OTRA,
  id: 'pc-4',
  nombre: 'Taller 1',
  tipo: 'taller',
  estado: 'pendiente',
  activadaEn: null,
};
const REVO: Dispositivo = { ...OTRA, id: 'pc-5', nombre: 'Vieja', estado: 'revocada' };
const TODAS = [PROPIA, OTRA, SUSP, PEND, REVO];

const pagina = (datos: Dispositivo[], total = datos.length) => ({
  datos,
  pagina: 1,
  tamano: 50,
  total,
});

async function montar(permisos = PERMISOS) {
  vi.stubGlobal('isSecureContext', true);
  const { ctl } = await configurarConPc(await identidadDePrueba('pc-propia'));
  await conSesionConPc(ctl, permisos);
  const f = TestBed.createComponent(Pcs);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conLista(datos: Dispositivo[] = TODAS) {
  const m = await montar();
  m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(datos));
  await asentar(m.f);
  return m;
}
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement | null;
const confirmarCon = (texto: string) =>
  Array.from((dialogo() as HTMLElement).querySelectorAll('button'))
    .find((b) => b.textContent?.trim() === texto)
    ?.click();

/** Los cierres de quien descarta. */
const esc = () =>
  (document.querySelector('.ui-dialogo') as HTMLElement).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('PCs (IT-017, alcance 4; SPEC-SYN-001 §5 y §7)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    vi.unstubAllGlobals();
  });

  describe('lista y filtros', () => {
    it('FR-SYN-001: muestra nombre, tipo, estado y última actividad, y marca la PC propia', async () => {
      const { el } = await conLista();
      const t = el.textContent ?? '';
      for (const x of [
        'Caja 1 (esta PC)',
        'Mostrador 2',
        'Mostrador',
        'Almacén',
        'Suspendida',
        'Revocada',
        'Pendiente de activar',
        'Sin actividad',
      ]) {
        expect(t, x).toContain(x);
      }
      expect(el.querySelector('[data-resumen]')?.textContent).toContain('5 PCs');
    });

    it('sin syn.dispositivo.administrar no pide nada y lo dice', async () => {
      const { f, ctl, el } = await montar([{ permiso: 'core.rol.administrar', limite: null }]);
      await asentar(f);
      ctl.expectNone((r) => r.url.startsWith(LISTA));
      expect(el.textContent).toContain('No tiene permiso');
    });

    it('el filtro por estado manda ?estado= y vuelve a la página 1', async () => {
      const m = await conLista();
      (m.el.querySelectorAll('[role="combobox"]')[0] as HTMLElement).click();
      await asentar(m.f);
      Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
        .find((o) => o.textContent?.trim() === 'Suspendidas')
        ?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne((r) => r.url === LISTA);
      expect(q.request.params.get('estado')).toBe('suspendida');
      expect(q.request.params.get('pagina')).toBe('1');
      q.flush(pagina([SUSP]));
      await asentar(m.f);
    });

    it('el filtro por tipo manda ?tipo= y «Quitar filtros» los limpia', async () => {
      const m = await conLista();
      (m.el.querySelectorAll('[role="combobox"]')[1] as HTMLElement).click();
      await asentar(m.f);
      Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
        .find((o) => o.textContent?.trim() === 'Caja')
        ?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne((r) => r.url === LISTA);
      expect(q.request.params.get('tipo')).toBe('caja');
      q.flush(pagina([]));
      await asentar(m.f);
      boton(m.el, 'Quitar filtros')?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne((x) => x.url === LISTA);
      expect(r.request.params.has('tipo')).toBe(false);
      r.flush(pagina(TODAS));
    });

    it('un error al listar se dice con «Reintentar»', async () => {
      const m = await montar();
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush({}, { status: 500, statusText: 'x' });
      await asentar(m.f);
      expect(m.el.querySelector('[data-error]')?.textContent).toContain('Reintentar');
    });
  });

  describe('registrar y código', () => {
    async function abrirRegistro() {
      const m = await conLista([PROPIA]);
      boton(m.el, 'Registrar PC')?.click();
      await asentar(m.f);
      return m;
    }

    it('pide nombre y tipo antes de llamar al servidor', async () => {
      const m = await abrirRegistro();
      boton(dialogo() as HTMLElement, 'Registrar PC')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');
      expect(dialogo()?.textContent).toContain('Escriba el nombre de la PC.');
      expect(dialogo()?.textContent).toContain('Elija el tipo de PC.');
    });

    it('FR-SYN-001: manda { nombre, tipo }, avisa y recarga la lista', async () => {
      const m = await abrirRegistro();
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de la PC'), '  Caja 3 ');
      (dialogo()?.querySelector('[role="combobox"]') as HTMLElement).click();
      await asentar(m.f);
      Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
        .find((o) => o.textContent?.trim() === 'Caja')
        ?.click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Registrar PC')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(LISTA);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ nombre: 'Caja 3', tipo: 'caja' });
      q.flush({ ...PEND, nombre: 'Caja 3', tipo: 'caja' }, { status: 201, statusText: 'Created' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([PROPIA, PEND]));
      await asentar(m.f);
      expect(TestBed.inject(NotificacionServicio).actual()?.texto).toContain('Caja 3');
      expect(dialogo()).toBeNull();
    });

    it('CP-SYN-51: el 422 de nombre repetido se explica dentro del diálogo', async () => {
      const m = await abrirRegistro();
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de la PC'), 'Caja 1');
      (dialogo()?.querySelector('[role="combobox"]') as HTMLElement).click();
      await asentar(m.f);
      (document.querySelector('[role="option"]') as HTMLElement).click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Registrar PC')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(LISTA)
        .flush({ codigo: 'syn.dispositivo.nombre_repetido' }, { status: 422, statusText: 'x' });
      await asentar(m.f);
      expect(dialogo()?.textContent).toContain('Ya existe una PC con ese nombre');
    });

    it('BR-SYN-002: el código se muestra una sola vez con su vencimiento y no queda en la pantalla ni en el estado', async () => {
      const m = await conLista();
      boton(m.el, 'Generar código de Taller 1')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/pc-4/codigo`);
      expect(q.request.method).toBe('POST');
      q.flush(
        { codigo: '48215937', venceEn: '2026-12-01T10:15:00Z' },
        { status: 201, statusText: 'Created' },
      );
      await asentar(m.f);
      expect(dialogo()?.querySelector('[data-codigo]')?.textContent).toBe('48215937');
      expect(dialogo()?.querySelector('[data-vencimiento]')?.textContent).toContain('Vence el');
      boton(dialogo() as HTMLElement, 'Listo')?.click();
      await asentar(m.f);
      expect(dialogo()).toBeNull();
      expect(document.body.textContent).not.toContain('48215937');
      expect(contieneTexto(m.f.componentInstance as object, '48215937')).toBe(false);
    });

    it('«Generar código» solo se ofrece a una PC pendiente', async () => {
      const { el } = await conLista();
      expect(boton(el, 'Generar código de Taller 1')).not.toBeNull();
      for (const n of ['Caja 1', 'Mostrador 2', 'Almacén 1', 'Vieja']) {
        expect(boton(el, `Generar código de ${n}`), n).toBeNull();
      }
    });
  });

  describe('suspender, reactivar y revocar', () => {
    it('suspender: cancelar no llama al servidor; confirmar manda POST /suspender y recarga', async () => {
      const m = await conLista();
      boton(m.el, 'Suspender Mostrador 2')?.click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');
      boton(m.el, 'Suspender Mostrador 2')?.click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/pc-2/suspender`);
      expect(q.request.method).toBe('POST');
      q.flush({ ...OTRA, estado: 'suspendida' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(TODAS));
      await asentar(m.f);
      expect(TestBed.inject(NotificacionServicio).actual()?.texto).toContain('suspendida');
    });

    it('reactivar una suspendida: confirma y manda POST /reactivar', async () => {
      const m = await conLista();
      boton(m.el, 'Reactivar Almacén 1')?.click();
      await asentar(m.f);
      confirmarCon('Reactivar');
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/pc-3/reactivar`).flush({ ...SUSP, estado: 'activa' });
    });

    it('revocar es reforzada: hay que escribir el nombre de la PC y solo entonces manda POST /revocar', async () => {
      const m = await conLista();
      boton(m.el, 'Revocar Mostrador 2')?.click();
      await asentar(m.f);
      // IT-851 (enmienda de SPEC-SYN-001 §7): revocar ya no es definitivo.
      expect(dialogo()?.textContent).toContain(
        'Revocar cierra las sesiones abiertas de Mostrador 2',
      );
      const aceptar = () =>
        Array.from((dialogo() as HTMLElement).querySelectorAll('button')).find(
          (b) => b.textContent?.trim() === 'Revocar',
        ) as HTMLButtonElement;
      expect(aceptar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Escriba «Mostrador 2»'), 'mostrador');
      await asentar(m.f);
      expect(aceptar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Escriba «Mostrador 2»'), 'Mostrador 2');
      await asentar(m.f);
      expect(aceptar().disabled).toBe(false);
      m.ctl.expectNone((r) => r.method === 'POST');
      aceptar().click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/pc-2/revocar`).flush({ ...OTRA, estado: 'revocada' });
    });

    it('DEC-091: la PC propia no ofrece suspender ni revocar', async () => {
      const { el } = await conLista();
      expect(boton(el, 'Suspender Caja 1')).toBeNull();
      expect(boton(el, 'Revocar Caja 1')).toBeNull();
      expect(boton(el, 'Suspender Mostrador 2')).not.toBeNull();
    });

    it('DEC-091: si aun así el servidor responde 422 es_el_de_la_sesion, lo explica', async () => {
      const m = await conLista();
      boton(m.el, 'Suspender Mostrador 2')?.click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/pc-2/suspender`)
        .flush({ codigo: 'syn.dispositivo.es_el_de_la_sesion' }, { status: 422, statusText: 'x' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(TODAS));
      await asentar(m.f);
      expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
        'No puedes suspender ni revocar la computadora desde la que estás trabajando',
      );
    });

    it('una PC revocada no ofrece reactivar ni revocar; una suspendida ofrece reactivar y revocar, no suspender', async () => {
      const { el } = await conLista();
      expect(boton(el, 'Reactivar Vieja')).toBeNull();
      expect(boton(el, 'Revocar Vieja')).toBeNull();
      expect(boton(el, 'Suspender Almacén 1')).toBeNull();
      expect(boton(el, 'Reactivar Almacén 1')).not.toBeNull();
      expect(boton(el, 'Revocar Almacén 1')).not.toBeNull();
    });

    it('409 transición no válida: lo explica sin detalles internos', async () => {
      const m = await conLista();
      boton(m.el, 'Reactivar Almacén 1')?.click();
      await asentar(m.f);
      confirmarCon('Reactivar');
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/pc-3/reactivar`)
        .flush(
          { codigo: 'syn.dispositivo.transicion_invalida', detalle: 'traza' },
          { status: 409, statusText: 'x' },
        );
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(TODAS));
      await asentar(m.f);
      const t = m.el.querySelector('[data-error-accion]')?.textContent ?? '';
      expect(t).toContain('no es válida en el estado actual');
      expect(t).not.toContain('traza');
    });
  });

  describe('teclado y accesibilidad', () => {
    it('Alt+N abre el registro y Esc lo cierra sin llamar al servidor', async () => {
      const { f, ctl } = await conLista([PROPIA]);
      document.dispatchEvent(
        new KeyboardEvent('keydown', { key: 'n', altKey: true, bubbles: true, cancelable: true }),
      );
      await asentar(f);
      expect(dialogo()).not.toBeNull();
      dialogo()?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(f);
      expect(dialogo()).toBeNull();
      ctl.expectNone((r) => r.method === 'POST');
    });

    it('la confirmación de revocar es un alertdialog y Esc la cierra sin revocar', async () => {
      const m = await conLista();
      boton(m.el, 'Revocar Mostrador 2')?.click();
      await asentar(m.f);
      expect(document.querySelector('[role="alertdialog"]')).not.toBeNull();
      dialogo()?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(m.f);
      expect(dialogo()).toBeNull();
      m.ctl.expectNone((r) => r.method === 'POST');
    });

    it('axe: la lista, el registro, el código y la confirmación reforzada, sin violaciones', async () => {
      const m = await conLista();
      expect(await violacionesAxe(m.el)).toEqual([]);
      boton(m.el, 'Registrar PC')?.click();
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
      boton(dialogo() as HTMLElement, 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(TODAS));
      await asentar(m.f);
      boton(m.el, 'Generar código de Taller 1')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/pc-4/codigo`)
        .flush({ codigo: '48215937', venceEn: '2026-12-01T10:15:00Z' });
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
      boton(dialogo() as HTMLElement, 'Listo')?.click();
      await asentar(m.f);
      boton(m.el, 'Revocar Mostrador 2')?.click();
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
    });
  });

  it('IT-335, F3: con el registro en vuelo, Esc y «Cancelar» no cierran sin confirmar', async () => {
    const m = await conLista([PROPIA]);
    boton(m.el, 'Registrar PC')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de la PC'), 'Caja 3');
    (dialogo() as HTMLElement)
      .querySelector<HTMLElement>('ui-selector button, [role="combobox"]')
      ?.click();
    await asentar(m.f);
    (document.querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    boton(dialogo() as HTMLElement, 'Registrar PC')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    for (const cerrar of [esc, () => boton(capa(), 'Cancelar')?.click()]) {
      cerrar();
      await asentar(m.f);
      expect(alerta()?.textContent).toContain('puede quedar registrada');
      responder('Cancelar');
      await asentar(m.f);
      expect(capa().querySelector('app-pc-nueva')).not.toBeNull();
    }
    q.flush({ ...PEND, nombre: 'Caja 3' }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(capa().querySelector('app-pc-nueva')).toBeNull();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([PROPIA, PEND]));
  });

  it('IT-339: el registro en vuelo cerrado sin confirmar vuelve a leer la lista', async () => {
    const m = await conLista([PROPIA]);
    boton(m.el, 'Registrar PC')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de la PC'), 'Caja 3');
    (dialogo() as HTMLElement)
      .querySelector<HTMLElement>('ui-selector button, [role="combobox"]')
      ?.click();
    await asentar(m.f);
    (document.querySelector('[role="option"]') as HTMLElement).click();
    await asentar(m.f);
    boton(dialogo() as HTMLElement, 'Registrar PC')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    esc();
    await asentar(m.f);
    responder('Cerrar sin confirmar');
    await asentar(m.f);
    expect(capa().querySelector('app-pc-nueva')).toBeNull();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([PROPIA]));
    q.flush({ ...PEND, nombre: 'Caja 3' }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await conLista();
    expect(m.el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=13`).flush(pagina([]));
    await asentar(m.f);
    (m.el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(m.f);
  });
});

describe('PCs: método, protección, código vigente y acciones nuevas (IT-851)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    vi.unstubAllGlobals();
  });

  const HUELLA = 'a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f9';
  const futuro = new Date(Date.now() + 10 * 60_000).toISOString();
  const pasado = new Date(Date.now() - 10 * 60_000).toISOString();
  const ACTIVA: Dispositivo = {
    ...OTRA,
    metodo: 'equipo',
    proteccion: 'tpm',
    codigoVenceEn: futuro,
    // Un doble que trajera la huella: la pantalla no debe pintarla nunca (criterio 1).
    ...({ huella: HUELLA } as object),
  };
  const PEND_CON_CODIGO: Dispositivo = { ...PEND, codigoVenceEn: futuro };
  const REVO_VIEJA: Dispositivo = { ...REVO, codigoVenceEn: pasado };
  const NUEVAS = [PROPIA, ACTIVA, SUSP, PEND_CON_CODIGO, REVO_VIEJA];
  const CON_BITACORA = [...PERMISOS, { permiso: 'core.bitacora.consultar', limite: null }];

  async function lista(datos: Dispositivo[] = NUEVAS, permisos = CON_BITACORA) {
    const m = await montar(permisos);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(datos));
    await asentar(m.f);
    return m;
  }
  const releer = async (m: Awaited<ReturnType<typeof lista>>, datos = NUEVAS) => {
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(datos));
    await asentar(m.f);
  };
  const acciones = (el: HTMLElement, nombre: string) =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('.acciones-fila button'))
      .map((b) => b.getAttribute('aria-label') ?? '')
      .filter((a) => a.endsWith(` ${nombre}`))
      .map((a) => a.slice(0, -nombre.length - 1));

  it('criterio 1 y M3: «Método», «Protección» y la hora del código vigente, sin huella ni código', async () => {
    const { el } = await lista();
    const t = el.textContent ?? '';
    expect(t).toContain('Método');
    expect(t).toContain('Protección');
    expect(t).toContain('Código sin usar');
    expect(t).toContain('Equipo');
    expect(t).toContain('TPM');
    expect(t).toContain('Navegador');
    expect(t).toContain(`Hasta las ${horaDe(futuro)}`);
    expect(horaDe(futuro)).toMatch(/^\d{2}:\d{2}$/);
    expect(el.innerHTML).not.toContain(HUELLA);
    expect(el.innerHTML).not.toContain(HUELLA.slice(0, 16));
    expect(el.innerHTML).not.toMatch(/\b\d{8}\b/);
  });

  it('IT-1072: «Acciones» reserva 14 × --space-12; sus botones no se recortan y la tabla se desplaza de lado si no caben', async () => {
    const { el } = await lista();
    const estilo =
      (el.querySelector('ui-tabla [style*="--plantilla"]') as HTMLElement).getAttribute('style') ??
      '';
    expect(estilo).toContain('minmax(calc(var(--space-12) * 14), 4fr)');
  });

  it('criterio 2: acciones de una PC pendiente con código vigente', async () => {
    const { el } = await lista();
    expect(acciones(el, 'Taller 1')).toEqual([
      'Generar código de',
      'Editar',
      'Anular código de',
      'Historial de',
    ]);
  });

  it('criterio 2: acciones de una PC activa (no propia) con código vigente', async () => {
    const { el } = await lista();
    expect(acciones(el, 'Mostrador 2')).toEqual([
      'Suspender',
      'Revocar',
      'Editar',
      'Autorizar de nuevo',
      'Anular código de',
      'Historial de',
    ]);
  });

  it('criterio 2 y M1: una suspendida no se autoriza de nuevo, no anula código y lo explica', async () => {
    const { el } = await lista([PROPIA, { ...SUSP, codigoVenceEn: futuro }]);
    expect(acciones(el, 'Almacén 1')).toEqual(['Reactivar', 'Revocar', 'Editar', 'Historial de']);
    expect(el.querySelector('[data-ayuda-suspendida]')?.textContent?.trim()).toBe(AYUDA_SUSPENDIDA);
  });

  it('criterio 2: una revocada se autoriza de nuevo y no se edita; sin código vigente no hay «Anular código»', async () => {
    const { el } = await lista();
    expect(acciones(el, 'Vieja')).toEqual(['Autorizar de nuevo', 'Historial de']);
  });

  it('criterio 8 y M5: la PC propia, reconocida por su certificado, no se suspende ni se revoca y sí se autoriza de nuevo', async () => {
    vi.stubGlobal('isSecureContext', true);
    const { ctl } = await configurarConPc(null);
    const c = TestBed.inject(EquipoServicio).consultar();
    ctl.expectOne(`${API}/syn/equipo`).flush({
      autorizado: true,
      dispositivoId: 'pc-2',
      nombre: 'Mostrador 2',
      tipo: 'mostrador',
      sucursal: { id: 'suc-1', codigo: 'MAT', nombre: 'Matriz' },
    });
    await c;
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    responderPermisos(ctl, PERMISOS);
    await Promise.resolve();
    const f = TestBed.createComponent(Pcs);
    f.detectChanges();
    ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(NUEVAS));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Mostrador 2 (esta PC)');
    expect(acciones(el, 'Mostrador 2')).toEqual([
      'Editar',
      'Autorizar de nuevo',
      'Anular código de',
    ]);
  });

  it('criterio 8: la PC propia del método anterior tampoco se suspende ni se revoca', async () => {
    const { el } = await lista();
    expect(acciones(el, 'Caja 1')).toEqual(['Editar', 'Autorizar de nuevo', 'Historial de']);
  });

  for (const pc of ['Mostrador 2', 'Vieja']) {
    it(`criterio 3 y M2: «Autorizar de nuevo» ${pc}: confirma, pide el código, lo muestra una vez y no queda al cerrar`, async () => {
      const m = await lista();
      boton(m.el, `Autorizar de nuevo ${pc}`)?.click();
      await asentar(m.f);
      expect(dialogo()?.textContent).toContain('el permiso anterior deja de servir');
      expect(dialogo()?.textContent).toContain('conserva nombre, caja e historial');
      confirmarCon('Generar código');
      await asentar(m.f);
      const id = NUEVAS.find((d) => d.nombre === pc)!.id;
      const q = m.ctl.expectOne(`${LISTA}/${id}/codigo`);
      expect(q.request.method).toBe('POST');
      q.flush({ codigo: '73925184', venceEn: futuro }, { status: 201, statusText: 'Created' });
      await asentar(m.f);
      expect(dialogo()?.querySelector('[data-codigo]')?.textContent).toBe('73925184');
      // Una PC del método nuevo usa el código en el programa de Windows; la del método anterior, en la página.
      expect(dialogo()?.textContent).toContain(
        pc === 'Mostrador 2'
          ? 'al correr el programa autorizar-equipo'
          : '«Activar esta computadora»',
      );
      boton(dialogo() as HTMLElement, 'Listo')?.click();
      await asentar(m.f);
      expect(dialogo()).toBeNull();
      expect(document.body.textContent).not.toContain('73925184');
      expect(contieneTexto(m.f.componentInstance as object, '73925184')).toBe(false);
      await releer(m);
    });
  }

  const errores: [string, number, string, string][] = [
    [
      '409 transicion_invalida',
      409,
      'syn.dispositivo.transicion_invalida',
      'no es válida en el estado actual',
    ],
    [
      '422 nombre_repetido',
      422,
      'syn.dispositivo.nombre_repetido',
      MENSAJE_AUTORIZAR_NOMBRE_REPETIDO,
    ],
    ['el error de licencia', 422, 'core.licencia.sin_cupo', 'No se pudo completar'],
  ];
  for (const [nombre, status, codigo, texto] of errores) {
    it(`criterio 4: ${nombre} al autorizar de nuevo muestra su texto y no abre el código`, async () => {
      const m = await lista();
      boton(m.el, 'Autorizar de nuevo Vieja')?.click();
      await asentar(m.f);
      confirmarCon('Generar código');
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/pc-5/codigo`).flush({ codigo }, { status, statusText: 'x' });
      await asentar(m.f);
      expect(dialogo()).toBeNull();
      expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(texto);
    });
  }

  it('criterio 5: «Anular código» manda DELETE …/codigo; con 204 relee y la columna queda en «—»', async () => {
    const m = await lista();
    boton(m.el, 'Anular código de Mostrador 2')?.click();
    await asentar(m.f);
    confirmarCon('Anular código');
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/pc-2/codigo`);
    expect(q.request.method).toBe('DELETE');
    q.flush(null, { status: 204, statusText: 'No Content' });
    await asentar(m.f);
    await releer(m, [PROPIA, { ...ACTIVA, codigoVenceEn: null }]);
    expect(m.el.textContent).not.toContain('Hasta las');
    expect(boton(m.el, 'Anular código de Mostrador 2')).toBeNull();
    expect(m.el.querySelector('[data-error-accion]')).toBeNull();
  });

  async function abrirEdicion(nombre = 'Mostrador 2') {
    const m = await lista();
    boton(m.el, `Editar ${nombre}`)?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de la PC'), 'Mostrador 3');
    boton(dialogo() as HTMLElement, 'Guardar')?.click();
    await asentar(m.f);
    return m;
  }

  it('criterio 6 y M4: «Editar» manda PATCH con nombre, tipo y `version`, y relee', async () => {
    const m = await abrirEdicion();
    const q = m.ctl.expectOne(`${LISTA}/pc-2`);
    expect(q.request.method).toBe('PATCH');
    expect(q.request.body).toEqual({ nombre: 'Mostrador 3', tipo: 'mostrador', version: 1 });
    q.flush({ ...ACTIVA, nombre: 'Mostrador 3', version: 2 });
    await asentar(m.f);
    await releer(m);
    expect(dialogo()).toBeNull();
  });

  it('criterio 6: 409 de concurrencia cierra, relee la lista y lo dice', async () => {
    const m = await abrirEdicion();
    m.ctl
      .expectOne(`${LISTA}/pc-2`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    await releer(m);
    expect(dialogo()).toBeNull();
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Otra persona cambió la PC',
    );
  });

  it('criterio 6: 422 nombre_repetido se dice dentro del diálogo', async () => {
    const m = await abrirEdicion();
    m.ctl
      .expectOne(`${LISTA}/pc-2`)
      .flush({ codigo: 'syn.dispositivo.nombre_repetido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(dialogo()?.textContent).toContain('Ya existe una PC con ese nombre');
  });

  it('criterio 7: «Historial» pide GET /core/bitacora con entidad pc y el id de la PC; la huella va recortada', async () => {
    const m = await lista();
    boton(m.el, 'Historial de Mostrador 2')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${API}/core/bitacora`);
    expect(q.request.params.get('entidad')).toBe('pc');
    expect(q.request.params.get('entidadId')).toBe('pc-2');
    const desde = new Date(q.request.params.get('desde')!).getTime();
    const hasta = new Date(q.request.params.get('hasta')!).getTime();
    expect(Math.round((hasta - desde) / 86_400_000)).toBe(31);
    q.flush({
      datos: [
        {
          id: 'b1',
          creadoEn: '2026-12-20T15:00:00Z',
          usuario: { id: 'u1', nombre: 'Ana' },
          entidad: 'pc',
          entidadId: 'pc-2',
          accion: 'autorizar_de_nuevo',
          valoresAnteriores: { huella: HUELLA },
        },
      ],
      pagina: 1,
      tamano: 20,
      total: 1,
    });
    await asentar(m.f);
    const t = dialogo()?.textContent ?? '';
    expect(t).toContain('Autorizar de nuevo');
    expect(t).toContain('Ana');
    expect(t).toContain(`huella anterior ${HUELLA.slice(0, 8)}`);
    expect(dialogo()?.innerHTML).not.toContain(HUELLA.slice(0, 9));
  });

  it('criterio 7 y M6: sin core.bitacora.consultar no hay «Historial»', async () => {
    const { el } = await lista(NUEVAS, PERMISOS);
    expect(el.querySelectorAll('[aria-label^="Historial de"]').length).toBe(0);
  });

  it('criterio 9: el texto de «Revocar» es el nuevo, literal, y ya no dice «definitivo»', async () => {
    const m = await lista();
    boton(m.el, 'Revocar Mostrador 2')?.click();
    await asentar(m.f);
    const t = dialogo()?.textContent ?? '';
    expect(t).toContain(
      'Revocar cierra las sesiones abiertas de Mostrador 2 y deja de poder operar. Para usarla otra vez, autorícela de nuevo con un código: conserva su nombre, su caja y su historial.',
    );
    expect(t).not.toContain('definitivo');
    expect(t).not.toContain('como otra PC');
  });

  it('criterio 10: cada acción nueva es un botón alcanzable con Tab y nombra la PC', async () => {
    const { el } = await lista();
    for (const a of [
      'Editar Mostrador 2',
      'Autorizar de nuevo Mostrador 2',
      'Anular código de Mostrador 2',
      'Historial de Mostrador 2',
    ]) {
      const b = boton(el, a);
      expect(b, a).not.toBeNull();
      expect(b?.tagName).toBe('BUTTON');
      expect(b?.type).toBe('button');
      expect(b?.tabIndex).toBeGreaterThanOrEqual(0);
    }
  });

  it('criterio 10: axe sin hallazgos en la lista y en los diálogos de autorizar de nuevo, editar e historial', async () => {
    const m = await lista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Autorizar de nuevo Vieja')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
    esc();
    await asentar(m.f);
    boton(m.el, 'Editar Mostrador 2')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
    esc();
    await asentar(m.f);
    await releer(m);
    boton(m.el, 'Historial de Mostrador 2')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === `${API}/core/bitacora`)
      .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
    await asentar(m.f);
    expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
  });
});

describe('PCs: textos claros de código, columnas y avisos (IT-1064)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    vi.unstubAllGlobals();
  });

  /** Texto del aviso del diálogo del código, con los espacios del HTML juntados. */
  const avisoDelCodigo = () => (dialogo()?.textContent ?? '').replace(/\s+/g, ' ');

  async function codigoDe(id: string, etiqueta: string, datos: Dispositivo[] = TODAS) {
    const m = await conLista(datos);
    boton(m.el, etiqueta)?.click();
    await asentar(m.f);
    if (etiqueta.startsWith('Autorizar de nuevo')) {
      confirmarCon('Generar código');
      await asentar(m.f);
    }
    m.ctl
      .expectOne(`${LISTA}/${id}/codigo`)
      .flush(
        { codigo: '61842957', venceEn: '2026-12-01T10:15:00Z' },
        { status: 201, statusText: 'Created' },
      );
    await asentar(m.f);
    return m;
  }

  it('(a) el código de una PC nueva (pendiente, sin método) se escribe en el programa autorizar-equipo', async () => {
    // El servidor da `navegador` a toda PC sin huella, también a una pendiente.
    await codigoDe('pc-4', 'Generar código de Taller 1');
    const t = avisoDelCodigo();
    expect(t).toContain(
      'Escríbalo en Taller 1 al correr el programa autorizar-equipo (lo explica la guía «Autorizar equipos»).',
    );
    expect(t).not.toContain('Activar esta computadora');
    expect(t).not.toMatch(/guion/i);
    const resaltados = Array.from(dialogo()?.querySelectorAll('strong, em') ?? []).map(
      (e) => e.textContent,
    );
    expect(resaltados).toContain('Taller 1');
    expect(resaltados).toContain('autorizar-equipo');
  });

  it('(b) con método navegador (no pendiente) sigue «Activar esta computadora»', async () => {
    await codigoDe('pc-5', 'Autorizar de nuevo Vieja');
    const t = avisoDelCodigo();
    expect(t).toContain('Escríbalo en Vieja, en la pantalla «Activar esta computadora».');
    expect(t).not.toContain('autorizar-equipo');
  });

  it('(c) «Método» y «Protección» tienen su ayuda, visible y en una nota con nombre, junto a la tabla', async () => {
    const { el } = await conLista();
    const encabezados = Array.from(el.querySelectorAll('[role="columnheader"]')).map((h) =>
      h.textContent?.trim(),
    );
    expect(encabezados).toContain('Método');
    expect(encabezados).toContain('Protección');
    const nota = el.querySelector('[role="note"]');
    expect(nota?.getAttribute('aria-label')).toBe('Qué significan Método y Protección');
    const metodo = nota?.querySelector('#ayuda-metodo');
    const proteccion = nota?.querySelector('#ayuda-proteccion');
    expect(metodo?.textContent?.replace(/\s+/g, ' ').trim()).toBe(`Método. ${AYUDA_METODO}`);
    expect(proteccion?.textContent?.replace(/\s+/g, ' ').trim()).toBe(
      `Protección. ${AYUDA_PROTECCION}`,
    );
    expect(AYUDA_METODO).toBe(
      'Equipo: autorizado con un certificado instalado en el equipo. Navegador: autorizada desde el navegador.',
    );
    expect(AYUDA_PROTECCION).toBe(
      'Dónde guarda la PC su permiso: TPM es el chip de seguridad; Software, el almacén de Windows; Archivo, un archivo protegido.',
    );
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('(d) el encabezado dice «Código sin usar» y ya no «Código vigente»', async () => {
    const { el } = await conLista();
    const encabezados = Array.from(el.querySelectorAll('[role="columnheader"]')).map((h) =>
      h.textContent?.trim(),
    );
    expect(encabezados).toContain('Código sin usar');
    expect(encabezados).not.toContain('Código vigente');
  });

  it('(e) los textos nuevos de «Autorizar de nuevo» y de la PC suspendida', async () => {
    const m = await conLista();
    expect(m.el.querySelector('[data-ayuda-suspendida]')?.textContent?.trim()).toBe(
      'Para autorizarla de nuevo, reactívela si va a seguir en uso, o revóquela si se reemplaza.',
    );
    expect(AYUDA_SUSPENDIDA).toBe(
      'Para autorizarla de nuevo, reactívela si va a seguir en uso, o revóquela si se reemplaza.',
    );
    boton(m.el, 'Autorizar de nuevo Vieja')?.click();
    await asentar(m.f);
    const t = dialogo()?.textContent ?? '';
    expect(t).toContain(
      'Se genera un código para Vieja. Cuando la PC lo use, el permiso anterior deja de servir; conserva nombre, caja e historial.',
    );
    for (const palabra of [/identidad/i, /vigente/i, /guion/i]) {
      expect(t).not.toMatch(palabra);
      expect(AYUDA_SUSPENDIDA).not.toMatch(palabra);
      expect(AYUDA_METODO).not.toMatch(palabra);
      expect(AYUDA_PROTECCION).not.toMatch(palabra);
    }
  });
});

describe('PCs: teléfonos y tabletas, y el tipo de una PC ya autorizada (IT-1118)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    vi.unstubAllGlobals();
  });

  const elegir = async (m: Awaited<ReturnType<typeof conLista>>, combo: Element, texto: string) => {
    (combo as HTMLElement).click();
    await asentar(m.f);
    Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
      .find((o) => o.textContent?.trim() === texto)
      ?.click();
    await asentar(m.f);
  };
  const texto = () => (dialogo()?.textContent ?? '').replace(/\s+/g, ' ');

  for (const [etiqueta, tipo] of [
    ['Teléfono', 'movil'],
    ['Tableta', 'tableta'],
  ] as const) {
    it(`el filtro ofrece «${etiqueta}» y manda ?tipo=${tipo}`, async () => {
      const m = await conLista();
      await elegir(m, m.el.querySelectorAll('[role="combobox"]')[1], etiqueta);
      const q = m.ctl.expectOne((r) => r.url === LISTA);
      expect(q.request.params.get('tipo')).toBe(tipo);
      q.flush(pagina([]));
    });

    it(`el alta ofrece «${etiqueta}», cambia su texto y manda tipo ${tipo}`, async () => {
      const m = await conLista([PROPIA]);
      boton(m.el, 'Registrar PC')?.click();
      await asentar(m.f);
      const d = dialogo() as HTMLElement;
      escribir(campoPorEtiqueta(d, 'Nombre de la PC'), 'Equipo 7');
      await elegir(m, d.querySelector('[role="combobox"]') as Element, etiqueta);
      expect(texto()).toContain(
        'Después de registrarla, genere su código y escríbalo en la página /autorizar-equipo del teléfono o tableta.',
      );
      expect(texto()).not.toContain('esa computadora');
      boton(d, 'Registrar PC')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(LISTA);
      expect(q.request.body).toEqual({ nombre: 'Equipo 7', tipo });
      q.flush({ ...PEND, nombre: 'Equipo 7', tipo }, { status: 201, statusText: 'Created' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([PROPIA]));
    });
  }

  it('el alta de una PC conserva el texto de siempre', async () => {
    const m = await conLista([PROPIA]);
    boton(m.el, 'Registrar PC')?.click();
    await asentar(m.f);
    await elegir(m, (dialogo() as HTMLElement).querySelector('[role="combobox"]')!, 'Caja');
    expect(texto()).toContain(
      'Después de registrarla, genere su código y escríbalo en esa computadora para activarla.',
    );
    expect(texto()).not.toContain('/autorizar-equipo');
  });

  const CASOS: readonly (readonly [string, Dispositivo, string])[] = [
    ['un teléfono pendiente', { ...PEND, tipo: 'movil' }, 'Generar código de Taller 1'],
    ['una tableta pendiente', { ...PEND, tipo: 'tableta' }, 'Generar código de Taller 1'],
    [
      'un teléfono revocado',
      { ...REVO, tipo: 'movil', metodo: 'equipo' },
      'Autorizar de nuevo Vieja',
    ],
    [
      'un teléfono activo',
      { ...OTRA, tipo: 'movil', metodo: 'equipo' },
      'Autorizar de nuevo Mostrador 2',
    ],
  ];
  for (const [caso, pc, accion] of CASOS) {
    it(`el código de ${caso} manda a /autorizar-equipo`, async () => {
      const m = await conLista([pc]);
      boton(m.el, accion)?.click();
      await asentar(m.f);
      if (accion.startsWith('Autorizar de nuevo')) {
        confirmarCon('Generar código');
        await asentar(m.f);
      }
      m.ctl
        .expectOne(`${LISTA}/${pc.id}/codigo`)
        .flush(
          { codigo: '61842957', venceEn: '2026-12-01T10:15:00Z' },
          { status: 201, statusText: 'Created' },
        );
      await asentar(m.f);
      expect(texto()).toContain(`Escríbalo en el teléfono o tableta ${pc.nombre}: abra ahí`);
      expect(texto()).toContain('/autorizar-equipo');
      expect(texto()).not.toContain('programa');
      expect(texto()).not.toContain('Activar esta computadora');
    });
  }

  for (const [caso, pc] of [
    ['activa', OTRA],
    ['suspendida', SUSP],
  ] as const) {
    it(`«Editar» una PC ${caso} no deja cambiar el tipo y dice por qué`, async () => {
      const m = await conLista();
      boton(m.el, `Editar ${pc.nombre}`)?.click();
      await asentar(m.f);
      const combo = (dialogo() as HTMLElement).querySelector('[role="combobox"]') as HTMLElement;
      combo.click();
      await asentar(m.f);
      expect(document.querySelector('[role="option"]')).toBeNull();
      expect(texto()).toContain('El tipo no se cambia en una PC ya autorizada.');
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
    });
  }

  it('«Editar» una pendiente sí deja cambiar el tipo', async () => {
    const m = await conLista();
    boton(m.el, 'Editar Taller 1')?.click();
    await asentar(m.f);
    await elegir(m, (dialogo() as HTMLElement).querySelector('[role="combobox"]')!, 'Teléfono');
    expect(texto()).not.toContain('El tipo no se cambia');
    boton(dialogo() as HTMLElement, 'Guardar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/pc-4`);
    expect(q.request.body).toEqual({ nombre: 'Taller 1', tipo: 'movil', version: 1 });
  });
});
