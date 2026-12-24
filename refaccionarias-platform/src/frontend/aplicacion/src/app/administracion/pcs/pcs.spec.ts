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
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Pcs } from './pcs';

const LISTA = `${API}/syn/dispositivos`;
const PERMISOS = [{ permiso: 'syn.dispositivo.administrar', limite: null }];
const base = {
  sucursalId: 'suc-1',
  descripcion: { navegador: 'Chrome 130', sistema: 'Windows' },
  version: 1,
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
      expect(el.textContent).toContain('No tienes permiso');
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
      expect(dialogo()?.textContent).toContain('Escribe el nombre de la PC.');
      expect(dialogo()?.textContent).toContain('Elige el tipo de PC.');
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
      expect(dialogo()?.textContent).toContain('definitivo');
      const aceptar = () =>
        Array.from((dialogo() as HTMLElement).querySelectorAll('button')).find(
          (b) => b.textContent?.trim() === 'Revocar',
        ) as HTMLButtonElement;
      expect(aceptar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Escribe «Mostrador 2»'), 'mostrador');
      await asentar(m.f);
      expect(aceptar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Escribe «Mostrador 2»'), 'Mostrador 2');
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

    it('una PC revocada no ofrece ninguna acción; una suspendida ofrece reactivar y revocar, no suspender', async () => {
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
