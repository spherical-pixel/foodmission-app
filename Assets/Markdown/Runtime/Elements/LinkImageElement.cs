using System;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace BrewedInk.MarkdownSupport
{
    public class LinkImageElement : VisualElement
    {
        private VisualElement _line;
        private Texture2D _texture;
        private UMarkdownContext _context;
        private MarkdownLinkUri _uri;
        public LinkImageElement(UMarkdownContext context, VisualElement line, string title, MarkdownLinkUri uri)
        {
            _context = context;
            _line = line;
            tooltip = title;
            _uri = uri;

            schedule.Execute(() =>
            {
                try
                {
                    GetImage();
                }
                catch (Exception ex)
                {
                    // Foodmission: no hardcoded English text in the UI; hide the image and log instead
                    Fail("texture error: " + ex.Message);
                }
            });
        }

        /// <summary>Image description from the Markdown alt text, for accessibility.</summary>
        public string AltText => tooltip;
        
        MarkdownVisualElement FindRoot()
        {
            var candidate = parent;
            while (candidate != null)
            {
                if (candidate is MarkdownVisualElement root)
                    return root;
                candidate = candidate.parent;
            }
            return null;
        }

        public void AddOpenUrlClick(MarkdownLinkUri linkUri)
        {
            AddOnClick(() =>
            {
                linkUri.Open(FindRoot());
            });
        }

        public void AddOnClick(Action action)
        {
            AddToClassList("clickable");
            RegisterCallback<MouseDownEvent>(evt =>
            {
                action();
            });
            
        }

        void Size()
        {
            if (_texture == null)
            {
                return;
            }

            // Foodmission: the line has no width before its first layout; wait for its GeometryChangedEvent
            var maxWidth = _line.contentRect.width;
            if (float.IsNaN(maxWidth) || maxWidth <= 0f)
            {
                return;
            }

            var x = Mathf.Min(maxWidth, _texture.width);
            var aspect = _texture.width / (float)_texture.height;
            style.width = x;
            style.height = x / aspect;
        }

        void GetImage()
        {
            switch (_uri.type)
            {
                case MarkdownLinkType.Web:
                    DownloadImage();
                    break;
                case MarkdownLinkType.File:
                    LoadImage();
                    break;
                case MarkdownLinkType.Local:
                    Fail("an image link cannot be a document anchor");
                    break;
            }
        }

        void LoadImage()
        {
            _context.textureLoader(_context, _uri, ApplyTexture);
        }

        void DownloadImage()
        {
            var www = UnityWebRequestTexture.GetTexture(_uri.qualifiedLink);
            var op = www.SendWebRequest();

            op.completed += (_) =>
            {
                if (www.result != UnityWebRequest.Result.Success)
                {
                    Fail("download failed: " + www.error);
                }
                else
                {
                    ApplyTexture(((DownloadHandlerTexture)www.downloadHandler).texture);
                }
                www.Dispose();
            };
        }

        void ApplyTexture(Texture2D tex)
        {
            if (tex == null)
            {
                Fail("no texture available");
                return;
            }
            _texture = tex;
            style.backgroundImage = new StyleBackground(tex);
            Size();
            _line.RegisterCallback<GeometryChangedEvent>(_ => Size());
        }

        void Fail(string reason)
        {
            style.display = DisplayStyle.None;
            Debug.LogWarning($"[LinkImageElement] Image '{_uri?.qualifiedLink}' not shown: {reason}");
        }
    }
}
