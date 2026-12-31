import { TestBed } from '@angular/core/testing';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CONCEPTO_A } from '../../pruebas/inv';
import { Traspasos } from './traspasos';

const L1 = {
  id: 'tl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidadSolicitada: 9,
  cantidadEnviada: 9,
  cantidadRecibida: 0,
  cantidadDanada: 0,
  diferencia: 0,
};
const L2 = { ...L1, id: 'tl-2', conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Concepto dos' };
const ENVIADO = {
  id: 'tp-1',
  folio: 'TP-0001',
  almacenOrigenId: 'al-1',
  almacenDestinoId: 'al-2',
  estado: 'enviado',
  motivo: null,
  solicitadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  autorizadoPor: null,
  enviadoPor: null,
  enviadoEn: null,
  cerradoEn: null,
  ajusteId: null,
  lineas: [L1, L2],
  version: 4,
};
const BARRAS = {
  ...CONCEPTO_A,
  codigos: [{ codigo: 'BARRAS-1' }],
};
const consulta = (c: string) => `${API}/cat/conceptos?pagina=1&tamano=5&codigo=${c}`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;
const entradas = () => panel().querySelectorAll<HTMLInputElement>('[data-recibida-linea]');
const campo = () => panel().querySelector('[data-lectura] input') as HTMLInputElement;
const confirmar = () => panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement;
const entrar = (e: Element) => {
  const ev = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
  e.dispatchEvent(ev);
  return ev;
};

describe('IT-330: recepción y envío de un traspaso con lector (SPEC-INV-002 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(t: object = ENVIADO, accion = '[data-recibir]') {
    const ctl = configurar();
    await conSesion(
      ctl,
      permisos(
        'inv.traspaso.solicitar',
        'inv.traspaso.recibir',
        'inv.existencia.consultar',
        'cat.producto.consultar',
      ),
    );
    const f = TestBed.createComponent(Traspasos);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(`${INV}/traspasos?pagina=1&tamano=50&destino=almacen`).flush(pagina([t]));
    const esperar = () => asentar(f);
    await esperar();
    boton(f.nativeElement, 'Ver traspaso TP-0001')?.click();
    await esperar();
    ctl.expectOne(`${INV}/traspasos/tp-1`).flush(t);
    await esperar();
    (panel().querySelector(accion) as HTMLButtonElement).click();
    await esperar();
    const leer = async (codigo: string) => {
      escribir(campoPorEtiqueta(panel(), 'Código de barras'), codigo);
      (panel().querySelector('[data-lectura]') as HTMLFormElement).dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
      await esperar();
    };
    return { ctl, esperar, leer };
  }

  it('K4: un código ajeno no se queda en el campo y el siguiente suma', async () => {
    const m = await abrir();
    await m.leer('ZZZ');
    expect(campo().value).toBe('');
    m.ctl.expectOne(consulta('ZZZ')).flush(pagina([], 5));
    await m.esperar();
    expect(panel().textContent).toContain('Ese código no está en este traspaso');
    await m.leer('cod-001');
    expect(entradas()[0].value).toBe('1');
  });

  it('K4: dos lecturas con la consulta pendiente suman dos y confirmar espera', async () => {
    const m = await abrir();
    await m.leer('BARRAS-1');
    expect(campo().value).toBe('');
    expect(confirmar().disabled).toBe(true);
    boton(panel(), 'Cancelar')?.click();
    await m.esperar();
    expect(dialogo()?.textContent).toContain('Hay una captura sin guardar');
    boton(dialogo() as HTMLElement, 'Cancelar')?.click();
    await m.esperar();
    await m.leer('BARRAS-1');
    const [a, b] = m.ctl.match(consulta('BARRAS-1'));
    b.flush(pagina([BARRAS], 5));
    await m.esperar();
    expect(confirmar().disabled).toBe(true);
    a.flush(pagina([BARRAS], 5));
    await m.esperar();
    expect(entradas()[0].value).toBe('2');
    expect(confirmar().disabled).toBe(false);
  });

  it('K4: una consulta fallida queda a la vista, detiene la confirmación y se reintenta', async () => {
    const m = await abrir();
    await m.leer('BARRAS-1');
    m.ctl.expectOne(consulta('BARRAS-1')).error(new ProgressEvent('error'));
    await m.esperar();
    expect(confirmar().disabled).toBe(true);
    (panel().querySelector('[data-reintentar-lectura]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(consulta('BARRAS-1')).flush(pagina([BARRAS], 5));
    await m.esperar();
    expect(entradas()[0].value).toBe('1');
    expect(confirmar().disabled).toBe(false);
  });

  it('K5: Enter en una cantidad recibida o dañada devuelve el foco a la lectura', async () => {
    const m = await abrir();
    const danada = panel().querySelector<HTMLInputElement>('[data-danada-linea]');
    for (const entrada of [entradas()[0], danada as HTMLInputElement]) {
      entrada.focus();
      escribir(entrada, '3');
      expect(entrar(entrada).defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(campo());
    }
    await m.leer('cod-002');
    expect(entradas()[0].value).toBe('3');
    expect(entradas()[1].value).toBe('1');
  });

  it('K5: en el envío, Enter selecciona el texto para sobrescribirlo', async () => {
    await abrir({ ...ENVIADO, estado: 'autorizado' }, '[data-enviar]');
    const entrada = panel().querySelector('[data-enviar-linea]') as HTMLInputElement;
    entrada.focus();
    entrada.setSelectionRange(1, 1);
    expect(entrar(entrada).defaultPrevented).toBe(true);
    expect([entrada.selectionStart, entrada.selectionEnd]).toEqual([0, entrada.value.length]);
  });

  async function capturaEnRenglonPropio(t: object, accion: string, campos: readonly string[]) {
    await abrir(t, accion);
    const tabla = panel().querySelector('[data-lineas]') as HTMLTableElement;
    expect(tabla.querySelectorAll('thead th').length).toBe(6);
    const capturas = tabla.querySelectorAll('tr[data-captura-linea]');
    expect(capturas.length).toBe(2);
    for (const [i, l] of [L1, L2].entries()) {
      const celda = capturas[i].querySelector('td') as HTMLTableCellElement;
      expect(celda.colSpan).toBe(6);
      expect([...celda.querySelectorAll('input')].map((x) => x.getAttribute('aria-label'))).toEqual(
        campos.map((c) => c + l.nombre),
      );
    }
  }

  it('IT-1229: al recibir, la tabla conserva sus seis columnas y la captura va en un renglón por producto', async () => {
    await capturaEnRenglonPropio(ENVIADO, '[data-recibir]', [
      'Cantidad recibida ahora de ',
      'Cantidad dañada ahora de ',
    ]);
  });

  it('IT-1229: al enviar, la tabla conserva sus seis columnas y la cantidad va en un renglón por producto', async () => {
    await capturaEnRenglonPropio({ ...ENVIADO, estado: 'autorizado' }, '[data-enviar]', [
      'Cantidad a enviar de ',
    ]);
  });
});
