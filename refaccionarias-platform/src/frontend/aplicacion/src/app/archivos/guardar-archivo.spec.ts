import { RETARDO_PARA_LIBERAR_MS, guardarArchivo } from './guardar-archivo';

describe('guardarArchivo (IT-029, C5)', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('libera la URL de objeto después de la descarga, no en el mismo instante del clic', () => {
    vi.useFakeTimers();
    const crear = vi.fn(() => 'blob:prueba');
    const soltar = vi.fn();
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: crear, revokeObjectURL: soltar }));
    const pulsado: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      pulsado.push(`${this.download}|${this.href}`);
    });
    guardarArchivo(new Blob(['x']), 'plantilla.csv', document);
    expect(pulsado).toEqual(['plantilla.csv|blob:prueba']);
    expect(soltar).not.toHaveBeenCalled();
    vi.advanceTimersByTime(RETARDO_PARA_LIBERAR_MS - 1);
    expect(soltar).not.toHaveBeenCalled();
    vi.advanceTimersByTime(1);
    expect(soltar).toHaveBeenCalledExactlyOnceWith('blob:prueba');
    expect(document.querySelector('a[download]')).toBeNull();
  });
});
