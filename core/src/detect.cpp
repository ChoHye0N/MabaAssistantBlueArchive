// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
#include "maba/detect.h"

#include <algorithm>

namespace maba {

PageDetection CheckAnchors(IMatcher& matcher, const Frame& frame,
                           const std::vector<TemplateRef>& anchors) {
    PageDetection d;
    if (anchors.empty()) return d;
    d.min_score = 1.0;
    d.detected = true;
    for (const auto& anchor : anchors) {
        const MatchResult r = matcher.Find(frame, anchor);
        d.min_score = std::min(d.min_score, r.score);
        if (!r.found && d.detected) {
            d.detected = false;
            d.failed_anchor = anchor.file;
        }
        if (d.worst_anchor.empty() || r.score - anchor.threshold < d.worst_score - d.worst_threshold) {
            d.worst_anchor = anchor.file;
            d.worst_score = r.score;
            d.worst_threshold = anchor.threshold;
        }
    }
    return d;
}

PageDetection DetectPage(IMatcher& matcher, const Frame& frame, const PageDef& page) {
    return CheckAnchors(matcher, frame, page.anchors);
}

CurrentPage DetectCurrentPage(IMatcher& matcher, const Frame& frame,
                              const std::map<std::string, PageDef>& pages) {
    CurrentPage best;
    std::size_t best_anchors = 0;
    std::string closest;
    PageDetection closest_detection;
    for (const auto& [id, page] : pages) {  // std::map: ascending id, so ties keep the smaller id
        const PageDetection d = DetectPage(matcher, frame, page);
        if (!d.detected) {
            const auto miss = [](const PageDetection& p) { return p.worst_score - p.worst_threshold; };
            if (!d.worst_anchor.empty() && (closest.empty() || miss(d) > miss(closest_detection))) {
                closest = id;
                closest_detection = d;
            }
            continue;
        }
        const bool better = best.id.empty() || d.min_score > best.score ||
                            (d.min_score == best.score && page.anchors.size() > best_anchors);
        if (better) {
            best = {id, d.min_score};
            best_anchors = page.anchors.size();
        }
    }
    if (best.id.empty()) {
        best.closest = closest;
        best.closest_detection = closest_detection;
    }
    return best;
}

std::optional<LanguageGuess> GuessGameLanguage(
    IMatcher& current, const std::vector<std::pair<std::string, IMatcher*>>& others, const Frame& frame,
    const std::map<std::string, PageDef>& pages,
    const std::function<bool(const std::string& language, const std::string& file)>& own_template) {
    if (frame.empty() || !DetectCurrentPage(current, frame, pages).id.empty()) return std::nullopt;
    for (const auto& [language, matcher] : others) {
        if (!matcher) continue;
        for (const auto& [id, page] : pages) {
            const bool specific = std::any_of(page.anchors.begin(), page.anchors.end(), [&](const TemplateRef& a) {
                return own_template(language, a.file);
            });
            if (specific && DetectPage(*matcher, frame, page).detected) return LanguageGuess{language, id};
        }
    }
    return std::nullopt;
}

}  // namespace maba
