// Rich text editor for Body/Article fields (issue 0, Saad 2026-12-12).
// TinyMCE 7 community, self-hosted from /lib/tinymce — no CDN, no paid
// licence. The team writes simple formatted text; HTML code is only
// behind the Source button for whoever needs it.
(function () {
    "use strict";
    if (typeof tinymce === "undefined") return;

    function antiforgeryToken() {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : "";
    }

    tinymce.init({
        selector: "textarea.rich-editor",
        height: window.innerWidth < 768 ? 320 : 460,
        menubar: "edit view insert format table",
        plugins: "advlist autolink lists link image table code fullscreen preview wordcount searchreplace anchor charmap",
        toolbar:
            "undo redo | blocks | bold italic underline | alignleft aligncenter alignright alignjustify | " +
            "bullist numlist | blockquote | link image table charmap | removeformat | preview fullscreen | code",
        // Every button stays visible (wrapped rows) — the data-entry team
        // must never have to hunt behind an overflow "..." button.
        toolbar_mode: "wrap",
        block_formats: "Paragraph=p; Heading 2=h2; Heading 3=h3; Heading 4=h4",
        // Internal links stay as site paths (/lesco-bill), never absolute
        // URLs with the test-domain host baked in.
        relative_urls: false,
        remove_script_host: true,
        document_base_url: "/",
        link_list: window.__adminLinkList || [],
        link_title: false,
        target_list: [
            { title: "Same tab", value: "" },
            { title: "New tab", value: "_blank" }
        ],
        // Image upload goes to the admin endpoint (same JPG/PNG/WebP <2MB
        // validation as every other admin upload). The image dialog asks
        // for alt text ("Alternative description").
        images_upload_handler: function (blobInfo) {
            return new Promise(function (resolve, reject) {
                var form = new FormData();
                form.append("file", blobInfo.blob(), blobInfo.filename());
                fetch("/admin/editor-image", {
                    method: "POST",
                    headers: { "RequestVerificationToken": antiforgeryToken() },
                    body: form,
                    credentials: "same-origin"
                }).then(function (response) {
                    return response.json().then(function (json) {
                        if (!response.ok || !json.location) {
                            var msg = (json && json.error && json.error.message) || "Image upload failed.";
                            reject({ message: msg, remove: true });
                            return;
                        }
                        resolve(json.location);
                    });
                }).catch(function () {
                    reject({ message: "Image upload failed — check your connection.", remove: true });
                });
            });
        },
        image_caption: true,
        image_advtab: false,
        table_default_attributes: { border: "1" },
        table_default_styles: { "border-collapse": "collapse", width: "100%" },
        content_style:
            "body { font-family: Poppins, Arial, sans-serif; font-size: 16px; line-height: 1.7; color: #22303c; }" +
            "h2 { font-size: 28px; font-weight: 500; } h3 { font-size: 24px; font-weight: 500; }" +
            "h4 { font-size: 20px; font-weight: 500; } img { max-width: 100%; height: auto; }" +
            "table { border-collapse: collapse; width: 100%; } td, th { border: 1px solid #cfd8dc; padding: 8px; }",
        content_css: "/lib/tinymce/skins/content/default/content.min.css",
        branding: false,
        promotion: false,
        license_key: "gpl"
    });
})();
