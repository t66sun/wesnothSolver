#pragma once
#include "../model.hpp"

namespace wsnn::deep {
// The last layer is linear. Matrices are stored output-major on disk as in
// torch.nn.Linear and transposed once for contiguous CPU accumulation.
struct Layer {
    size_t width;
    std::vector<float> weights, bias;
};

struct Tuning {
    float plan = 0, march = 0, village = 0, attack = 0, safety = 0, leader = 0;
    float recruit = 0, adept = 0, ghost = 0, scout = 0, finish = 0, campaign = 0;
    float mission = 0, pressure = 0, muster = 0, screen = 0, opening = 0;
    void read(const JsonObject& tuning) {
        std::map<std::wstring,float*> keys{
            {L"plan",&plan}, {L"march",&march}, {L"village",&village}, {L"attack",&attack},
            {L"safety",&safety}, {L"leader",&leader}, {L"recruit",&recruit}, {L"adept",&adept},
            {L"ghost",&ghost}, {L"scout",&scout}, {L"finish",&finish}, {L"campaign",&campaign},
            {L"mission",&mission}, {L"pressure",&pressure}, {L"muster",&muster}, {L"screen",&screen},
            {L"opening",&opening}
        };
        for (const auto& kv : tuning) {
            auto it = keys.find(std::wstring(kv.Key()));
            require(it != keys.end(), "Unknown tuning key");
            float value = parameter(kv.Value().GetNumber());
            require(std::abs(value) <= 32, "Tuning is out of range");
            *it->second = value;
        }
    }
};

struct Dense {
    static constexpr size_t limit = 256;
    std::vector<Layer> layers;

    template<size_t N>
    float score(const std::array<float,N>& x) const {
        alignas(32) float a[limit], b[limit];
        const float* src = x.data();
        float* dst = a;
        size_t width = x.size();
        for (const auto& layer : layers) {
            const size_t n = layer.width;
            std::copy_n(layer.bias.data(),n,dst);
            const float* w = layer.weights.data();
            for (size_t i=0; i<width; ++i, w+=n) {
                float v = src[i];
                if (v == 0) continue;
                for (size_t j=0; j<n; ++j) dst[j] += v * w[j];
            }
            if (&layer == &layers.back()) {
                require(std::isfinite(dst[0]), "Non-finite score");
                return dst[0];
            }
            for (size_t j=0; j<n; ++j) dst[j] = std::max(dst[j],.05f*dst[j]);
            src = dst;
            dst = dst == a ? b : a;
            width = n;
        }
        throw std::logic_error("Empty network");
    }
};

inline Dense readLayers(const JsonObject& root, size_t width) {
    auto layers = root.GetNamedArray(L"layers");
    require(layers.Size() >= 2 && layers.Size() <= 6, "Invalid layer count");
    Dense network;
    for (const auto& item : layers) {
        auto layer = item.GetObject();
        auto rows = layer.GetNamedArray(L"weights");
        auto bias = layer.GetNamedArray(L"bias");
        const auto n = rows.Size();
        require(n > 0 && n <= Dense::limit && bias.Size() == n, "Invalid layer shape");
        Layer l{n,std::vector<float>(n*width),std::vector<float>(n)};
        for (uint32_t j=0; j<n; ++j) {
            l.bias[j] = parameter(bias.GetNumberAt(j));
            auto row = rows.GetArrayAt(j);
            require(row.Size() == width, "Invalid weight shape");
            for (uint32_t i=0; i<width; ++i) l.weights[i*n+j] = parameter(row.GetNumberAt(i));
        }
        network.layers.push_back(std::move(l));
        width = n;
    }
    require(width == 1, "Expected a scalar output");
    return network;
}

struct Network final : Scorer {
    Dense actor;
    Tuning tuning;
    float score(const Features& x) const override { return actor.score(x); }
#ifdef WSNN_VALUE
    static constexpr std::array<size_t,16> columns = {
        5,6,7,9,10,69,74,80,82,83,84,85,86,87,88,89
    };
    Dense critic;
    float strength = 0;
#endif
};

inline Network readNetwork(const std::filesystem::path& file) {
    std::ifstream input(file,std::ios::binary | std::ios::ate);
    require(input && input.tellg() > 0 && input.tellg() <= 4*1024*1024, "Missing or oversized deep model");
    std::string raw(static_cast<size_t>(input.tellg()),'\0');
    input.seekg(0);
    input.read(raw.data(),static_cast<std::streamsize>(raw.size()));
    require(input.good(), "Truncated deep model");
    auto root = parse(raw);
    require(root.GetNamedString(L"format") == L"wesnoth.deep.v1", "Unknown deep model format");
    require(root.GetNamedString(L"schema") == winrt::to_hstring(schema), "Wrong schema");
    auto inputs = root.GetNamedArray(L"inputs");
    require(inputs.Size() == inputCount, "Input size mismatch");
    for (uint32_t i=0; i<inputCount; ++i)
        require(inputs.GetStringAt(i) == winrt::to_hstring(names[i]), "Feature order mismatch");
    Network network;
    network.actor = readLayers(root,inputCount);
    if (root.HasKey(L"tuning")) network.tuning.read(root.GetNamedObject(L"tuning"));
#ifdef WSNN_VALUE
    if (root.HasKey(L"value")) {
        auto v = root.GetNamedObject(L"value");
        require(v.GetNamedString(L"format") == L"wesnoth.value.v1", "Invalid value model");
        auto fields = v.GetNamedArray(L"inputs");
        require(fields.Size() == Network::columns.size(), "Invalid value input count");
        for (uint32_t i=0; i<fields.Size(); ++i)
            require(fields.GetStringAt(i) == winrt::to_hstring(names[Network::columns[i]]), "Wrong value inputs");
        network.strength = parameter(v.GetNamedNumber(L"strength"));
        require(network.strength >= 0 && network.strength <= 32, "Invalid value strength");
        network.critic = readLayers(v,fields.Size());
    }
#endif
    return network;
}
} // namespace wsnn::deep
