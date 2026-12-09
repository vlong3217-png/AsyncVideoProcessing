(() => {
    const DEFAULT_API_BASE = "http://localhost:5273";
    const ALLOWED_EXTENSIONS = [".mp4", ".mov", ".avi", ".mkv"];
    const POLL_INTERVAL_MS = 2000;

    let apiBaseUrl = localStorage.getItem("asyncVideoApiBase") || DEFAULT_API_BASE;
    let videosCache = [];
    let selectedVideoId = null;
    let selectedFile = null;
    let activePollTimers = new Map();

    // DOM Elements
    const sidebar = document.getElementById("sidebar");
    const sidebarOverlay = document.getElementById("sidebarOverlay");
    const menuToggleBtn = document.getElementById("menuToggleBtn");
    const navItems = document.querySelectorAll(".nav-item");

    const apiBaseInput = document.getElementById("apiBaseInput");
    const saveApiBtn = document.getElementById("saveApiBtn");
    const refreshAllBtn = document.getElementById("refreshAllBtn");
    const retryConnectBtn = document.getElementById("retryConnectBtn");
    const apiStatusPill = document.getElementById("apiStatusPill");
    const apiStatusText = document.getElementById("apiStatusText");
    const connectionAlert = document.getElementById("connectionAlert");
    const connectionAlertMsg = document.getElementById("connectionAlertMsg");

    const statTotalVideos = document.getElementById("statTotalVideos");
    const statProcessingJobs = document.getElementById("statProcessingJobs");
    const statCompletedJobs = document.getElementById("statCompletedJobs");
    const statFailedJobs = document.getElementById("statFailedJobs");

    const dropZone = document.getElementById("dropZone");
    const videoFileInput = document.getElementById("videoFileInput");
    const selectedFileBox = document.getElementById("selectedFileBox");
    const selectedFileExt = document.getElementById("selectedFileExt");
    const selectedFileName = document.getElementById("selectedFileName");
    const selectedFileMeta = document.getElementById("selectedFileMeta");
    const clearFileBtn = document.getElementById("clearFileBtn");
    const uploadBtn = document.getElementById("uploadBtn");
    const uploadProgressWrap = document.getElementById("uploadProgressWrap");
    const uploadProgressLabel = document.getElementById("uploadProgressLabel");
    const uploadProgressPercent = document.getElementById("uploadProgressPercent");
    const uploadProgressBar = document.getElementById("uploadProgressBar");
    const uploadFeedback = document.getElementById("uploadFeedback");

    const searchVideoInput = document.getElementById("searchVideoInput");
    const videoListLoading = document.getElementById("videoListLoading");
    const videoListEmpty = document.getElementById("videoListEmpty");
    const videoTable = document.getElementById("videoTable");
    const videoTableBody = document.getElementById("videoTableBody");

    const detailPlaceholder = document.getElementById("detailPlaceholder");
    const detailContent = document.getElementById("detailContent");
    const detailFileName = document.getElementById("detailFileName");
    const detailVideoId = document.getElementById("detailVideoId");
    const detailFileSize = document.getElementById("detailFileSize");
    const detailContentType = document.getElementById("detailContentType");
    const detailUploadedAt = document.getElementById("detailUploadedAt");
    const reloadDetailBtn = document.getElementById("reloadDetailBtn");
    const taskButtons = document.querySelectorAll(".task-btn");
    const jobCreateFeedback = document.getElementById("jobCreateFeedback");
    const pollingIndicator = document.getElementById("pollingIndicator");
    const jobsEmpty = document.getElementById("jobsEmpty");
    const jobsList = document.getElementById("jobsList");

    const resultsSection = document.getElementById("resultsSection");
    const thumbnailResultCard = document.getElementById("thumbnailResultCard");
    const thumbnailPreviewImg = document.getElementById("thumbnailPreviewImg");
    const thumbnailDownloadLink = document.getElementById("thumbnailDownloadLink");
    const convertResultCard = document.getElementById("convertResultCard");
    const convertOutputPathText = document.getElementById("convertOutputPathText");
    const convertPreviewVideo = document.getElementById("convertPreviewVideo");
    const convertDownloadLink = document.getElementById("convertDownloadLink");
    const metadataResultCard = document.getElementById("metadataResultCard");
    const metadataJsonPre = document.getElementById("metadataJsonPre");
    const copyMetadataBtn = document.getElementById("copyMetadataBtn");
    const toastContainer = document.getElementById("toastContainer");

    // Helpers
    function normalizeBaseUrl(url) {
        return url.trim().replace(/\/+$/, "");
    }

    function formatBytes(bytes) {
        if (!Number.isFinite(bytes) || bytes <= 0) return "0 B";
        const units = ["B", "KB", "MB", "GB"];
        const index = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
        const value = bytes / Math.pow(1024, index);
        return `${value.toFixed(index === 0 ? 0 : 2)} ${units[index]}`;
    }

    function formatDate(dateString) {
        if (!dateString) return "-";
        const date = new Date(dateString);
        if (Number.isNaN(date.getTime())) return dateString;
        return date.toLocaleString("vi-VN");
    }

    function getExtension(fileName) {
        const idx = fileName.lastIndexOf(".");
        return idx >= 0 ? fileName.slice(idx).toLowerCase() : "";
    }

    function toStorageUrl(relativePath) {
        if (!relativePath) return null;
        const normalized = relativePath.replace(/\\/g, "/").replace(/^\/+/, "");
        if (normalized.startsWith("Storage/")) {
            return `${apiBaseUrl}/${normalized.replace("Storage/", "storage/")}`;
        }
        if (normalized.startsWith("storage/")) {
            return `${apiBaseUrl}/${normalized}`;
        }
        return null;
    }

    function showToast(message, type = "info") {
        const toast = document.createElement("div");
        toast.className = `toast ${type === "success" ? "toast-success" : type === "error" ? "toast-error" : ""}`;
        toast.textContent = message;
        toastContainer.appendChild(toast);
        setTimeout(() => toast.remove(), 4000);
    }

    function setFeedback(el, message, type) {
        if (!message) {
            el.classList.add("hidden");
            el.textContent = "";
            return;
        }
        el.textContent = message;
        el.className = `feedback-message ${type === "success" ? "feedback-success" : "feedback-error"}`;
    }

    function setApiStatus(isOnline, message) {
        apiStatusPill.className = `status-pill ${isOnline ? "status-pill-online" : "status-pill-offline"}`;
        apiStatusText.textContent = message;
        if (isOnline) {
            connectionAlert.classList.add("hidden");
        } else {
            connectionAlertMsg.textContent = `Vui lòng kiểm tra Media.Api đang chạy tại ${apiBaseUrl}.`;
            connectionAlert.classList.remove("hidden");
        }
    }

    function getStatusBadgeClass(status) {
        switch ((status || "").toLowerCase()) {
            case "pending": return "badge badge-pending";
            case "processing": return "badge badge-processing";
            case "completed": return "badge badge-completed";
            case "failed": return "badge badge-failed";
            default: return "badge badge-pending";
        }
    }

    async function apiFetch(path, options = {}) {
        const response = await fetch(`${apiBaseUrl}${path}`, options);
        if (!response.ok) {
            const text = await response.text();
            throw new Error(text || `HTTP ${response.status}`);
        }
        return response.json();
    }

    // Dashboard & Video List
    async function loadDashboardData() {
        videoListLoading.classList.remove("hidden");
        try {
            const [videos, jobs] = await Promise.all([
                apiFetch("/videos"),
                apiFetch("/jobs")
            ]);

            setApiStatus(true, "API Đã kết nối");
            videosCache = Array.isArray(videos) ? videos : [];

            const jobsListData = Array.isArray(jobs) ? jobs : [];
            statTotalVideos.textContent = videosCache.length;
            statProcessingJobs.textContent = jobsListData.filter(j =>
                j.status === "Pending" || j.status === "Processing"
            ).length;
            statCompletedJobs.textContent = jobsListData.filter(j => j.status === "Completed").length;
            statFailedJobs.textContent = jobsListData.filter(j => j.status === "Failed").length;

            renderVideoList();
        } catch (err) {
            setApiStatus(false, "Mất kết nối API");
            showToast(`Lỗi kết nối API: ${err.message}`, "error");
        } finally {
            videoListLoading.classList.add("hidden");
        }
    }

    function renderVideoList() {
        const keyword = searchVideoInput.value.trim().toLowerCase();
        const filtered = videosCache.filter(v =>
            v.fileName.toLowerCase().includes(keyword) ||
            v.id.toLowerCase().includes(keyword)
        );

        videoTableBody.innerHTML = "";

        if (filtered.length === 0) {
            videoTable.classList.add("hidden");
            videoListEmpty.classList.remove("hidden");
            return;
        }

        videoTable.classList.remove("hidden");
        videoListEmpty.classList.add("hidden");

        filtered.forEach(video => {
            const tr = document.createElement("tr");
            if (video.id === selectedVideoId) {
                tr.classList.add("selected-row");
            }

            const shortId = `${video.id.slice(0, 8)}...`;
            tr.innerHTML = `
                <td>
                    <div class="video-name-cell" title="${escapeHtml(video.fileName)}">${escapeHtml(video.fileName)}</div>
                </td>
                <td>${formatBytes(video.fileSize)}</td>
                <td>${formatDate(video.uploadedAt)}</td>
                <td><span class="mono" title="${escapeHtml(video.id)}">${escapeHtml(shortId)}</span></td>
                <td class="text-right">
                    <button type="button" class="btn btn-secondary btn-sm view-detail-btn" data-id="${escapeHtml(video.id)}">
                        Xem chi tiết
                    </button>
                </td>
            `;

            tr.querySelector(".view-detail-btn").addEventListener("click", () => {
                selectVideo(video.id);
            });

            videoTableBody.appendChild(tr);
        });
    }

    function escapeHtml(str) {
        return String(str ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#39;");
    }

    // Upload Video
    function handleFileSelection(file) {
        setFeedback(uploadFeedback, "", "");
        if (!file) return;

        const ext = getExtension(file.name);
        if (!ALLOWED_EXTENSIONS.includes(ext)) {
            selectedFile = null;
            selectedFileBox.classList.add("hidden");
            setFeedback(uploadFeedback, `Định dạng "${ext || "không rõ"}" không hợp lệ. Chỉ hỗ trợ MP4, MOV, AVI, MKV.`, "error");
            return;
        }

        selectedFile = file;
        selectedFileExt.textContent = ext.replace(".", "").toUpperCase();
        selectedFileName.textContent = file.name;
        selectedFileMeta.textContent = `${formatBytes(file.size)} • ${file.type || "video"}`;
        selectedFileBox.classList.remove("hidden");
    }

    function clearSelectedFile() {
        selectedFile = null;
        videoFileInput.value = "";
        selectedFileBox.classList.add("hidden");
        uploadProgressWrap.classList.add("hidden");
    }

    function uploadSelectedVideo() {
        if (!selectedFile) {
            setFeedback(uploadFeedback, "Vui lòng chọn video trước khi tải lên.", "error");
            return;
        }

        const formData = new FormData();
        formData.append("file", selectedFile);

        const xhr = new XMLHttpRequest();
        xhr.open("POST", `${apiBaseUrl}/videos`, true);

        uploadBtn.disabled = true;
        clearFileBtn.disabled = true;
        uploadProgressWrap.classList.remove("hidden");
        uploadProgressBar.style.width = "0%";
        uploadProgressPercent.textContent = "0%";
        uploadProgressLabel.textContent = "Đang tải video lên...";
        setFeedback(uploadFeedback, "", "");

        xhr.upload.addEventListener("progress", event => {
            if (event.lengthComputable) {
                const percent = Math.round((event.loaded / event.total) * 100);
                uploadProgressBar.style.width = `${percent}%`;
                uploadProgressPercent.textContent = `${percent}%`;
            }
        });

        xhr.addEventListener("load", async () => {
            uploadBtn.disabled = false;
            clearFileBtn.disabled = false;

            if (xhr.status >= 200 && xhr.status < 300) {
                let created = null;
                try {
                    created = JSON.parse(xhr.responseText);
                } catch {
                    created = null;
                }
                uploadProgressLabel.textContent = "Tải lên hoàn tất";
                setFeedback(uploadFeedback, "Tải video lên thành công!", "success");
                showToast("Đã tải video lên thành công.", "success");
                clearSelectedFile();
                await loadDashboardData();
                if (created && created.id) {
                    selectVideo(created.id);
                }
            } else {
                const errMsg = xhr.responseText || `Lỗi HTTP ${xhr.status}`;
                setFeedback(uploadFeedback, `Tải lên thất bại: ${errMsg}`, "error");
                showToast("Tải video lên thất bại.", "error");
            }
        });

        xhr.addEventListener("error", () => {
            uploadBtn.disabled = false;
            clearFileBtn.disabled = false;
            setFeedback(uploadFeedback, "Không thể kết nối tới API khi tải video lên.", "error");
            showToast("Lỗi kết nối khi tải video lên.", "error");
        });

        xhr.send(formData);
    }

    // Video Detail & Jobs
    async function selectVideo(videoId) {
        selectedVideoId = videoId;
        clearAllPollers();
        setFeedback(jobCreateFeedback, "", "");
        renderVideoList();
        await loadVideoDetail(videoId);
    }

    async function loadVideoDetail(videoId) {
        if (!videoId) return;
        try {
            const video = await apiFetch(`/videos/${videoId}`);
            detailPlaceholder.classList.add("hidden");
            detailContent.classList.remove("hidden");

            detailFileName.textContent = video.fileName;
            detailVideoId.textContent = `ID: ${video.id}`;
            detailFileSize.textContent = formatBytes(video.fileSize);
            detailContentType.textContent = video.contentType || "-";
            detailUploadedAt.textContent = formatDate(video.uploadedAt);

            const jobs = Array.isArray(video.jobs) ? video.jobs : [];
            renderJobs(jobs);
            renderResults(jobs);

            jobs.forEach(job => {
                if (job.status === "Pending" || job.status === "Processing") {
                    startPollingJob(job.id);
                }
            });
        } catch (err) {
            showToast(`Không thể tải chi tiết video: ${err.message}`, "error");
        }
    }

    function renderJobs(jobs) {
        jobsList.innerHTML = "";
        if (!jobs || jobs.length === 0) {
            jobsEmpty.classList.remove("hidden");
            return;
        }
        jobsEmpty.classList.add("hidden");

        jobs.forEach(job => {
            const item = document.createElement("div");
            item.className = "job-item";
            item.dataset.jobId = job.id;
            item.innerHTML = `
                <div class="job-item-left">
                    <span class="job-task-name">${escapeHtml(job.taskType)}</span>
                    <span class="job-time">Tạo lúc: ${formatDate(job.createdAt)}</span>
                </div>
                <div class="job-item-right">
                    <span class="${getStatusBadgeClass(job.status)}">${escapeHtml(job.status)}</span>
                </div>
            `;
            jobsList.appendChild(item);
        });
    }

    function renderResults(jobs) {
        const completedThumb = jobs.find(j => j.taskType === "Thumbnail" && j.status === "Completed" && j.result?.thumbnailPath);
        const completedMeta = jobs.find(j => j.taskType === "Metadata" && j.status === "Completed" && j.result?.metadataJson);
        const completedConvert = jobs.find(j => j.taskType === "Convert" && j.status === "Completed" && j.result?.outputPath);

        const hasAny = Boolean(completedThumb || completedMeta || completedConvert);
        resultsSection.classList.toggle("hidden", !hasAny);

        // Thumbnail
        if (completedThumb) {
            const url = toStorageUrl(completedThumb.result.thumbnailPath);
            if (url) {
                thumbnailResultCard.classList.remove("hidden");
                thumbnailPreviewImg.src = url;
                thumbnailDownloadLink.href = url;
            } else {
                thumbnailResultCard.classList.add("hidden");
            }
        } else {
            thumbnailResultCard.classList.add("hidden");
        }

        // Convert
        if (completedConvert) {
            const url = toStorageUrl(completedConvert.result.outputPath);
            if (url) {
                convertResultCard.classList.remove("hidden");
                convertOutputPathText.textContent = completedConvert.result.outputPath;
                convertPreviewVideo.src = url;
                convertDownloadLink.href = url;
            } else {
                convertResultCard.classList.add("hidden");
            }
        } else {
            convertResultCard.classList.add("hidden");
        }

        // Metadata
        if (completedMeta) {
            metadataResultCard.classList.remove("hidden");
            try {
                const parsed = JSON.parse(completedMeta.result.metadataJson);
                metadataJsonPre.textContent = JSON.stringify(parsed, null, 2);
            } catch {
                metadataJsonPre.textContent = completedMeta.result.metadataJson;
            }
        } else {
            metadataResultCard.classList.add("hidden");
        }
    }

    async function createJob(taskType) {
        if (!selectedVideoId) {
            showToast("Vui lòng chọn video trước khi tạo tác vụ.", "error");
            return;
        }

        setFeedback(jobCreateFeedback, "", "");
        taskButtons.forEach(btn => { btn.disabled = true; });

        try {
            const job = await apiFetch(`/videos/${selectedVideoId}/jobs`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ taskType })
            });

            setFeedback(jobCreateFeedback, `Đã tạo Job ${job.taskType} (${job.status}).`, "success");
            showToast(`Đã gửi tác vụ ${job.taskType}.`, "success");

            await Promise.all([
                loadVideoDetail(selectedVideoId),
                loadDashboardData()
            ]);

            startPollingJob(job.id);
        } catch (err) {
            setFeedback(jobCreateFeedback, `Tạo Job thất bại: ${err.message}`, "error");
            showToast(`Tạo Job thất bại: ${err.message}`, "error");
        } finally {
            taskButtons.forEach(btn => { btn.disabled = false; });
        }
    }

    function updatePollingIndicator() {
        pollingIndicator.classList.toggle("hidden", activePollTimers.size === 0);
    }

    function clearAllPollers() {
        activePollTimers.forEach(timerId => clearInterval(timerId));
        activePollTimers.clear();
        updatePollingIndicator();
    }

    function startPollingJob(jobId) {
        if (activePollTimers.has(jobId)) return;

        const timerId = setInterval(async () => {
            try {
                const job = await apiFetch(`/jobs/${jobId}`);
                if (job.status === "Completed" || job.status === "Failed") {
                    clearInterval(timerId);
                    activePollTimers.delete(jobId);
                    updatePollingIndicator();

                    if (job.status === "Completed") {
                        showToast(`Job ${job.taskType} đã hoàn thành!`, "success");
                    } else {
                        showToast(`Job ${job.taskType} xử lý thất bại.`, "error");
                    }

                    await Promise.all([
                        loadDashboardData(),
                        selectedVideoId === job.videoId ? loadVideoDetail(selectedVideoId) : Promise.resolve()
                    ]);
                } else {
                    const row = jobsList.querySelector(`[data-job-id="${jobId}"] .badge`);
                    if (row) {
                        row.className = getStatusBadgeClass(job.status);
                        row.textContent = job.status;
                    }
                }
            } catch {
                // Keep polling silently on transient error
            }
        }, POLL_INTERVAL_MS);

        activePollTimers.set(jobId, timerId);
        updatePollingIndicator();
    }

    // Events
    menuToggleBtn.addEventListener("click", () => {
        sidebar.classList.toggle("open");
        sidebarOverlay.classList.toggle("open");
    });

    sidebarOverlay.addEventListener("click", () => {
        sidebar.classList.remove("open");
        sidebarOverlay.classList.remove("open");
    });

    navItems.forEach(item => {
        item.addEventListener("click", () => {
            navItems.forEach(n => n.classList.remove("active"));
            item.classList.add("active");
            sidebar.classList.remove("open");
            sidebarOverlay.classList.remove("open");
        });
    });

    saveApiBtn.addEventListener("click", () => {
        const val = normalizeBaseUrl(apiBaseInput.value);
        if (!val) return;
        apiBaseUrl = val;
        localStorage.setItem("asyncVideoApiBase", apiBaseUrl);
        showToast(`Đã cập nhật API: ${apiBaseUrl}`, "success");
        loadDashboardData();
    });

    refreshAllBtn.addEventListener("click", () => {
        loadDashboardData();
        if (selectedVideoId) loadVideoDetail(selectedVideoId);
    });

    retryConnectBtn.addEventListener("click", loadDashboardData);
    reloadDetailBtn.addEventListener("click", () => loadVideoDetail(selectedVideoId));

    dropZone.addEventListener("click", () => videoFileInput.click());
    dropZone.addEventListener("keydown", e => {
        if (e.key === "Enter" || e.key === " ") {
            e.preventDefault();
            videoFileInput.click();
        }
    });

    dropZone.addEventListener("dragover", e => {
        e.preventDefault();
        dropZone.classList.add("drag-over");
    });

    dropZone.addEventListener("dragleave", () => {
        dropZone.classList.remove("drag-over");
    });

    dropZone.addEventListener("drop", e => {
        e.preventDefault();
        dropZone.classList.remove("drag-over");
        const file = e.dataTransfer?.files?.[0];
        handleFileSelection(file);
    });

    videoFileInput.addEventListener("change", e => {
        handleFileSelection(e.target.files?.[0]);
    });

    clearFileBtn.addEventListener("click", clearSelectedFile);
    uploadBtn.addEventListener("click", uploadSelectedVideo);
    searchVideoInput.addEventListener("input", renderVideoList);

    taskButtons.forEach(btn => {
        btn.addEventListener("click", () => createJob(btn.dataset.task));
    });

    copyMetadataBtn.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(metadataJsonPre.textContent);
            showToast("Đã sao chép Metadata JSON.", "success");
        } catch {
            showToast("Không thể sao chép vào clipboard.", "error");
        }
    });

    // Init
    apiBaseInput.value = apiBaseUrl;
    loadDashboardData();
})();
