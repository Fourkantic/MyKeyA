using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MyKeyA.UI
{
    // MonoGame has no clipboard API. DesktopGL already ships SDL2, which has one, so we call it directly.
    internal static class Clipboard
    {
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr SDL_GetClipboardText();

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SDL_SetClipboardText(byte[] utf8Text);

        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SDL_free(IntPtr memory);

        public static string GetText()
        {
            try
            {
                IntPtr pointer = SDL_GetClipboardText();
                if (pointer == IntPtr.Zero)
                    return "";

                string text = Marshal.PtrToStringUTF8(pointer);
                SDL_free(pointer);
                return text ?? "";
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                return "";
            }
        }

        public static bool SetText(string text)
        {
            try
            {
                return SDL_SetClipboardText(Encoding.UTF8.GetBytes(text + "\0")) == 0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}
