/** Qué equipo abre la página (IT-855). Solo decide qué se muestra: quien autoriza es el servidor. */
export type EquipoDetectado =
  | { readonly tipo: 'pc' }
  | {
      readonly tipo: 'movil';
      readonly plataforma: 'ios' | 'android';
      /** iPhone o iPad fuera de Safari, o Android fuera de Chrome (DEC-314, decisión 1). */
      readonly otroNavegador: boolean;
    };

/** Navegadores de iOS que no son Safari: los de otras marcas y los incrustados en una aplicación. */
const OTRO_EN_IOS = /CriOS|FxiOS|EdgiOS|OPiOS|OPT\/|GSA\/|DuckDuckGo|FBAN|FBAV|Instagram|Line\//;

/** Navegadores de Android que también dicen «Chrome», y los incrustados en una aplicación. */
const OTRO_EN_ANDROID =
  /EdgA\/|SamsungBrowser|OPR\/|YaBrowser|UCBrowser|MiuiBrowser|HuaweiBrowser|DuckDuckGo|FBAN|FBAV|Instagram|Line\/|; wv\)/;

export function detectarEquipo(
  nav: Pick<Navigator, 'userAgent'> & { readonly maxTouchPoints?: number },
): EquipoDetectado {
  const ua = nav.userAgent ?? '';
  // Un iPad moderno se presenta como Mac: lo delata la pantalla táctil.
  const ios =
    /iPhone|iPad|iPod/.test(ua) || (/Macintosh/.test(ua) && (nav.maxTouchPoints ?? 0) > 1);
  if (ios) {
    return {
      tipo: 'movil',
      plataforma: 'ios',
      otroNavegador: OTRO_EN_IOS.test(ua) || !/Safari\//.test(ua),
    };
  }
  if (/Android/.test(ua)) {
    return {
      tipo: 'movil',
      plataforma: 'android',
      otroNavegador: OTRO_EN_ANDROID.test(ua) || !/Chrome\//.test(ua),
    };
  }
  return { tipo: 'pc' };
}
